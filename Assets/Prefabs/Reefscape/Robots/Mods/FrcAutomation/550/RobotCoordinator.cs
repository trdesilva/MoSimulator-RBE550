using System.Collections.Generic;
using Games.Reefscape.Scoring.Scorers;
using RobotFramework;
using UnityEngine;

public class RobotCoordinator : MonoBehaviour
{
    private readonly List<AutoDriver> robots = new List<AutoDriver>();
    private MatchState matchState;
    private FieldMap2D fieldMap;

    private void Awake()
    {
        RefreshReferences();
    }

    private void RefreshReferences()
    {
        if (matchState == null)
        {
            matchState = GetComponent<MatchState>();
            if (matchState == null) matchState = FindFirstObjectByType<MatchState>();
        }

        if (fieldMap == null)
        {
            fieldMap = GetComponent<FieldMap2D>();
            if (fieldMap == null) fieldMap = FindFirstObjectByType<FieldMap2D>();
        }
    }

    public void RegisterRobot(AutoDriver robot)
    {
        if (robot == null || robots.Contains(robot)) return;
        robots.Add(robot);
    }

    public void UnregisterRobot(AutoDriver robot)
    {
        if (robot == null) return;
        robots.Remove(robot);
    }

    public AutoDriver GetOtherRobot(AutoDriver robot)
    {
        if (robot == null) return null;
        FieldMap2D.ReefAlliance alliance = robot.MapAlliancePublic;
        for (int i = 0; i < robots.Count; i++)
        {
            AutoDriver candidate = robots[i];
            if (candidate != null &&
                candidate != robot &&
                candidate.isActiveAndEnabled &&
                candidate.MapAlliancePublic == alliance)
            {
                return candidate;
            }
        }
        return null;
    }

    public float ComputeHeuristic(AutoDriver robot, Vector2 targetXZ)
    {
        float selfDist = Mathf.Pow(Vector2.Distance(robot.PositionXZ, targetXZ), 1.6f);
        AutoDriver other = GetOtherRobot(robot);
        return other != null
            ? selfDist - Mathf.Pow(Vector2.Distance(other.PositionXZ, targetXZ), 1.4f)
            : selfDist;
    }

    public bool PlanNextTask(AutoDriver robot)
    {
        RefreshReferences();
        if (robot == null || matchState == null) return false;
        if (fieldMap == null) fieldMap = robot.FieldMap;
        if (fieldMap == null) return false;
        if (matchState.alliance != robot.MapAlliancePublic) return false;
        if (!matchState.allianceState.reefAlgaeInitialized) return false;

        AutoDriver other = GetOtherRobot(robot);

        if (robot.IsCarryingAlgae)
        {
            return AssignCarriedAlgaeDestination(robot, other);
        }

        if (robot.IsCarryingCoral)
        {
            return AssignCarriedCoralDestination(robot, other);
        }

        // Priority 3: 5 Coral at L4 (L4 cannot be blocked by Algae)
        if (TryAssignCoralOrBlockingAlgae(robot, other, AutoDriver.CoralLevel.L4, 5)) return true;
        // Priority 4 (+ 1/2 if blocked): 5 Coral at L3
        if (TryAssignCoralOrBlockingAlgae(robot, other, AutoDriver.CoralLevel.L3, 5)) return true;
        // Priority 5 (+ 1/2 if blocked): 5 Coral at L2
        if (TryAssignCoralOrBlockingAlgae(robot, other, AutoDriver.CoralLevel.L2, 5)) return true;
        // Priority 6 (+ 1/2 if blocked): 5 Coral at L1
        if (TryAssignCoralOrBlockingAlgae(robot, other, AutoDriver.CoralLevel.L1, 5)) return true;
        // Priority 7: Remaining L4 slots
        if (TryAssignCoralOrBlockingAlgae(robot, other, AutoDriver.CoralLevel.L4, -1)) return true;
        // Priority 8: Any remaining available Algae (not on opposing Reef) in Net
        if (TryAssignRemainingAlgaeToNet(robot, other)) return true;
        // Priority 9 (+ 1/2 if blocked): Remaining L3 slots
        if (TryAssignCoralOrBlockingAlgae(robot, other, AutoDriver.CoralLevel.L3, -1)) return true;
        // Priority 10 (+ 1/2 if blocked): Remaining L2 slots
        if (TryAssignCoralOrBlockingAlgae(robot, other, AutoDriver.CoralLevel.L2, -1)) return true;
        // Priority 11 (+ 1/2 if blocked): Remaining L1
        if (TryAssignCoralOrBlockingAlgae(robot, other, AutoDriver.CoralLevel.L1, -1)) return true;

        return false;
    }

    private bool AssignCarriedAlgaeDestination(AutoDriver robot, AutoDriver other)
    {
        if (ShouldUseProcessor(other))
        {
            robot.AssignAlgaeScoreDestination(false, -1);
            return true;
        }

        int section = FindBestAvailableNetSection(robot, other);
        if (section < 0) return false;
        robot.AssignAlgaeScoreDestination(true, section);
        return true;
    }

    private bool AssignCarriedCoralDestination(AutoDriver robot, AutoDriver other)
    {
        AutoDriver.CoralLevel[] order =
        {
            AutoDriver.CoralLevel.L4,
            AutoDriver.CoralLevel.L3,
            AutoDriver.CoralLevel.L2,
            AutoDriver.CoralLevel.L1,
            AutoDriver.CoralLevel.L4,
            AutoDriver.CoralLevel.L3,
            AutoDriver.CoralLevel.L2,
            AutoDriver.CoralLevel.L1
        };
        int[] quotas = { 5, 5, 5, 5, -1, -1, -1, -1 };

        for (int i = 0; i < order.Length; i++)
        {
            if (quotas[i] > 0 && GetEffectiveCoralCount(order[i], other) >= quotas[i]) continue;
            AutoDriver.ReefTarget target = FindBestCoralTarget(robot, other, order[i], requireUnblocked: true);
            if (target != null)
            {
                robot.AssignCoralTask(target, null);
                return true;
            }
        }
        return false;
    }

    private bool TryAssignCoralOrBlockingAlgae(
        AutoDriver robot,
        AutoDriver other,
        AutoDriver.CoralLevel level,
        int maxCount)
    {
        if (maxCount > 0 && GetEffectiveCoralCount(level, other) >= maxCount)
        {
            return false;
        }

        // Prefer any unblocked, unreserved slot at this level before treating Algae on another face as blocking.
        AutoDriver.ReefTarget bestTarget = FindBestCoralTarget(robot, other, level, requireUnblocked: true);
        if (bestTarget == null)
        {
            if (level == AutoDriver.CoralLevel.L4)
            {
                return false;
            }

            AutoDriver.ReefTarget blockedTarget = FindBestCoralTarget(robot, other, level, requireUnblocked: false);
            if (blockedTarget == null || !matchState.IsFaceBlocked(blockedTarget.node, fieldMap))
            {
                return false;
            }

            // Priorities 1 & 2: Algae blocks all available slots at this level; score it in Processor (until >= 1) or Net.
            int faceNum = blockedTarget.node.faceNumber;
            MatchState.ReefFaceState face = matchState.GetReefFace(faceNum);
            GameObject faceAlgae = face != null && face.algaePiece != null
                ? face.algaePiece
                : AlgaeMatchStateSync.FindFaceAlgae(fieldMap.GetReefL1ScoringNode(robot.MapAlliancePublic, faceNum));

            if (faceAlgae != null && (other == null || other.AlgaeTarget != faceAlgae))
            {
                if (ShouldUseProcessor(other))
                {
                    robot.AssignAlgaeTask(faceNum, faceAlgae, false, -1);
                    return true;
                }

                int netSection = FindBestAvailableNetSection(robot, other);
                if (netSection >= 0)
                {
                    robot.AssignAlgaeTask(faceNum, faceAlgae, true, netSection);
                    return true;
                }
            }

            return false;
        }

        GameObject coral = FindBestLooseCoral(robot);
        if (coral != null)
        {
            robot.AssignCoralTask(bestTarget, coral);
            return true;
        }

        // Edge case: No loose Coral exists; drive to an unreserved back-corner Coral Station to spawn Coral.
        FieldMap2D.TaskLocation station = FindBestCoralStation(robot);
        if (station != null)
        {
            robot.AssignCoralStationTask(bestTarget, station);
            return true;
        }

        return false;
    }

    private bool TryAssignRemainingAlgaeToNet(AutoDriver robot, AutoDriver other)
    {
        int netSection = FindBestAvailableNetSection(robot, other);
        if (netSection < 0) return false;

        ICollection<GameObject> allAlgae = robot.GetPerceivedWithTag("Algae");
        if (allAlgae == null || allAlgae.Count == 0)
        {
            allAlgae = GameObject.FindGameObjectsWithTag("Algae");
        }

        FieldMap2D.ReefAlliance alliance = robot.MapAlliancePublic;
        FieldMap2D.ReefAlliance opposing = alliance == FieldMap2D.ReefAlliance.Blue
            ? FieldMap2D.ReefAlliance.Red
            : FieldMap2D.ReefAlliance.Blue;

        GameObject bestAlgae = null;
        int bestFace = 0;
        float bestHeuristic = float.PositiveInfinity;

        foreach (GameObject piece in allAlgae)
        {
            if (piece == null || !piece.activeInHierarchy) continue;
            if (piece.GetComponentInParent<RobotBase>() != null) continue;
            if (other != null && other.AlgaeTarget == piece) continue;

            Vector3 pos = piece.transform.position;
            Vector2 posXZ = new Vector2(pos.x, pos.z);
            if (!fieldMap.IsInsideField(posXZ)) continue;
            if (pos.y > 1.8f) continue; // Already elevated in Net
            if (IsAlgaeInScorer(piece)) continue;
            if (IsAlgaeOnAllianceReef(piece, opposing, out _)) continue;

            int ownReefFace = 0;
            bool onOwnReef = IsAlgaeOnAllianceReef(piece, alliance, out ownReefFace);
            if (onOwnReef)
            {
                if (other != null && IsFaceReservedBy(other, ownReefFace)) continue;
            }
            else
            {
                bool onFloor = pos.y <= robot.FloorMaxHeight;
                bool onStack = pos.y >= robot.GroundMinHeight && pos.y <= robot.GroundMaxHeight;
                if (!onFloor && !onStack) continue;
            }

            Vector2 evalPos = onOwnReef
                ? fieldMap.GetReefL1ScoringNode(alliance, ownReefFace).positionXZ
                : posXZ;
            float h = ComputeHeuristic(robot, evalPos);
            if (h < bestHeuristic)
            {
                bestHeuristic = h;
                bestAlgae = piece;
                bestFace = ownReefFace;
            }
        }

        if (bestAlgae == null) return false;

        robot.AssignAlgaeTask(bestFace, bestAlgae, true, netSection);
        return true;
    }

    public GameObject FindBestLooseCoral(AutoDriver robot)
    {
        if (robot == null) return null;
        AutoDriver other = GetOtherRobot(robot);
        ICollection<GameObject> corals = robot.GetPerceivedWithTag("Coral");
        if (corals == null) return null;

        GameObject best = null;
        float bestHeuristic = float.PositiveInfinity;

        foreach (GameObject coral in corals)
        {
            if (!robot.IsLooseCoralCandidate(coral)) continue;
            if (other != null && other.TargetCoral == coral) continue;

            Vector2 posXZ = new Vector2(coral.transform.position.x, coral.transform.position.z);
            float h = ComputeHeuristic(robot, posXZ);
            if (h < bestHeuristic)
            {
                bestHeuristic = h;
                best = coral;
            }
        }

        return best;
    }

    public FieldMap2D.TaskLocation FindBestCoralStation(AutoDriver robot)
    {
        if (robot == null || fieldMap == null) return null;
        AutoDriver other = GetOtherRobot(robot);
        List<FieldMap2D.TaskLocation> stations = fieldMap.GetAllianceCoralStations(robot.MapAlliancePublic);

        FieldMap2D.TaskLocation best = null;
        float bestHeuristic = float.PositiveInfinity;

        for (int i = 0; i < stations.Count; i++)
        {
            FieldMap2D.TaskLocation station = stations[i];
            if (other != null && other.TargetCoralStation == station) continue;

            float h = ComputeHeuristic(robot, station.positionXZ);
            if (h < bestHeuristic)
            {
                bestHeuristic = h;
                best = station;
            }
        }

        // If the only station was also used by the teammate and none else exists, fall back to closest.
        if (best == null && stations.Count > 0)
        {
            for (int i = 0; i < stations.Count; i++)
            {
                float h = ComputeHeuristic(robot, stations[i].positionXZ);
                if (h < bestHeuristic)
                {
                    bestHeuristic = h;
                    best = stations[i];
                }
            }
        }

        return best;
    }

    private AutoDriver.ReefTarget FindBestCoralTarget(
        AutoDriver robot,
        AutoDriver other,
        AutoDriver.CoralLevel level,
        bool requireUnblocked)
    {
        IReadOnlyList<AutoDriver.ReefTarget> targets = robot.ReefTargets;
        AutoDriver.ReefTarget best = null;
        float bestHeuristic = float.PositiveInfinity;

        for (int i = 0; i < targets.Count; i++)
        {
            AutoDriver.ReefTarget target = targets[i];
            if (target.level != level) continue;
            if (robot.IsBranchOccupiedPublic(target)) continue;
            if (other != null && IsFaceReservedBy(other, target.node.faceNumber)) continue;
            if (requireUnblocked && level != AutoDriver.CoralLevel.L4 && matchState.IsFaceBlocked(target.node, fieldMap)) continue;

            float h = ComputeHeuristic(robot, target.positionXZ);
            if (h < bestHeuristic)
            {
                bestHeuristic = h;
                best = target;
            }
        }

        return best;
    }

    private int FindBestAvailableNetSection(AutoDriver robot, AutoDriver other)
    {
        int sectionCount = FieldMap2D.BargeScoringSectionCount;
        int bestSection = -1;
        float bestHeuristic = float.PositiveInfinity;

        for (int i = 0; i < sectionCount; i++)
        {
            if (other != null && other.IsRunningAlgaeTask && other.NextScoreNet && other.AssignedNetSection == i)
            {
                continue;
            }

            if (!fieldMap.TryGetBargeScoringPose(
                    robot.MapAlliancePublic,
                    i,
                    sectionCount,
                    robot.BargeStandOff,
                    robot.BargeHeadingOffset,
                    out Vector2 goalXZ,
                    out _))
            {
                continue;
            }

            float h = ComputeHeuristic(robot, goalXZ);
            if (h < bestHeuristic)
            {
                bestHeuristic = h;
                bestSection = i;
            }
        }

        return bestSection;
    }

    private bool ShouldUseProcessor(AutoDriver other)
    {
        bool otherUsingProcessor = other != null && other.IsRunningAlgaeTask && !other.NextScoreNet;
        return !otherUsingProcessor && matchState.GetProcessorAlgaeScored() < 1;
    }

    private int GetEffectiveCoralCount(AutoDriver.CoralLevel level, AutoDriver other)
    {
        int scored = level switch
        {
            AutoDriver.CoralLevel.L4 => matchState.GetL4CoralCount(),
            AutoDriver.CoralLevel.L3 => matchState.GetL3CoralCount(),
            AutoDriver.CoralLevel.L2 => matchState.GetL2CoralCount(),
            AutoDriver.CoralLevel.L1 => matchState.GetL1CoralCount(),
            _ => 0
        };

        if (other != null && other.ActiveCoralTarget != null && other.ActiveCoralTarget.level == level)
        {
            scored++;
        }

        return scored;
    }

    private static bool IsFaceReservedBy(AutoDriver other, int faceNumber)
    {
        if (other == null || faceNumber <= 0) return false;
        if (other.ActiveCoralTarget != null && other.ActiveCoralTarget.node.faceNumber == faceNumber) return true;
        return other.IsRunningAlgaeTask && other.ReefFaceGoal == faceNumber;
    }

    private bool IsAlgaeOnAllianceReef(GameObject piece, FieldMap2D.ReefAlliance alliance, out int faceNumber)
    {
        for (int f = 1; f <= 6; f++)
        {
            FieldMap2D.ReefL1ScoringNode node = fieldMap.GetReefL1ScoringNode(alliance, f);
            if (AlgaeMatchStateSync.FindFaceAlgae(node) == piece)
            {
                faceNumber = f;
                return true;
            }
        }

        faceNumber = 0;
        return false;
    }

    private static bool IsAlgaeInScorer(GameObject piece)
    {
        Collider pieceCol = piece.GetComponent<Collider>();
        if (pieceCol == null) pieceCol = piece.GetComponentInChildren<Collider>();
        if (pieceCol == null) return false;

        foreach (BargeScorer barge in FindObjectsByType<BargeScorer>(FindObjectsSortMode.None))
        {
            BoxCollider box = barge.GetComponent<BoxCollider>();
            if (box != null && box.bounds.Intersects(pieceCol.bounds)) return true;
        }

        foreach (ProcessorScorer proc in FindObjectsByType<ProcessorScorer>(FindObjectsSortMode.None))
        {
            foreach (BoxCollider box in proc.GetComponents<BoxCollider>())
            {
                if (box.isTrigger && box.bounds.Intersects(pieceCol.bounds)) return true;
            }
        }

        return false;
    }
}
