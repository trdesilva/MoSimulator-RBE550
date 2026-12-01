using System;
using System.Collections;
using System.Linq;
using GameSystems.Cameras;
using MoSimCore.Enums;
using MoSimCore.SceneTransitions;
using RobotFramework;
using UnityEngine;

namespace GameSystems.Management
{
    public class RobotSpawnController : MonoBehaviour
    {
        [SerializeField] private AudioListener listener;

        [SerializeField] private GameObject preloadPrefab;

        [field: SerializeField] public int PlayerCount { get; set; }
        [field: SerializeField] public GameObject[] BlueSpawnedRobots { get; private set; }
        [field: SerializeField] public bool[] BlueRobotsModded { get; private set; }
        [field: SerializeField] public GameObject[] RedSpawnedRobots { get; private set; }
        [field: SerializeField] public bool[] RedRobotsModded { get; private set; }

        [Header("Blue Cameras")] [SerializeField]
        private MainCameraScript blueMainCamera;

        [SerializeField] private ThirdPersonVCam blueThirdPersonCam;
        [SerializeField] private FirstPersonVCam blueFirstPersonCam;
        [SerializeField] private DriverStationVCam blueDriverStationCam;
        [SerializeField] private DriverStationVCam multiplayerBlueDriverStationCam;

        [Header("Red Cameras")] [SerializeField]
        private MainCameraScript redMainCamera;

        [SerializeField] private ThirdPersonVCam redThirdPersonCam;
        [SerializeField] private FirstPersonVCam redFirstPersonCam;
        [SerializeField] private DriverStationVCam redDriverStationCam;
        [SerializeField] private DriverStationVCam multiplayerRedDriverStationCam;

        [Header("Spawn Points")] [SerializeField]
        private Transform[] blueSpawnPoints;

        [SerializeField] private Transform[] redSpawnPoints;

        [SerializeField] private RobotMetadataSO robotOverride;

        private void Awake()
        {
            StartCoroutine(StartMatch());
        }

        public IEnumerator StartMatch()
        {
            listener.enabled = true;
            yield return new WaitUntil(() => 
                RobotLoader.Instance != null && RobotLoader.Instance.AllRobotsLoaded
            );

            if (PlayerCount > 1)
            {
                PlayerPrefs.SetInt("GameMode", 1);
                PlayerPrefs.SetInt("MultiplayerMode", 1);
                PlayerPrefs.SetInt("P2Alliance", 0);
            }
            else
            {
                PlayerPrefs.SetInt("GameMode", 0);
                PlayerPrefs.SetInt("MultiplayerMode", 0);
            }

            BlueSpawnedRobots = new GameObject[PlayerPrefs.GetInt("MultiplayerMode", 0) == 0 ? 1 : 2];
            RedSpawnedRobots = new GameObject[PlayerPrefs.GetInt("MultiplayerMode", 0) == 0 ? 1 : 2];
            BlueRobotsModded = new bool[BlueSpawnedRobots.Length];
            RedRobotsModded = new bool[RedSpawnedRobots.Length];
            var alliance = PlayerPrefs.GetInt("Alliance", 0) == 0 ? Alliance.Blue : Alliance.Red;
            var singleplayerCameraMode = (CameraMode)PlayerPrefs.GetInt("CameraMode", (int)CameraMode.ThirdPerson);
            var multiplayerBlueCameraMode =
                (CameraMode)PlayerPrefs.GetInt("MultiplayerBlueCameraMode", (int)CameraMode.ThirdPerson);
            var multiplayerRedCameraMode =
                (CameraMode)PlayerPrefs.GetInt("MultiplayerRedCameraMode", (int)CameraMode.ThirdPerson);

            switch (PlayerPrefs.GetInt("GameMode", 0))
            {
                case 0: // Singleplayer Mode
                    RobotMetadataSO selectedRobot = null;
                    if (MatchRuntimeService.Instance != null &&
                        MatchRuntimeService.Instance.CurrentMatchData != null)
                    {
                        selectedRobot = MatchRuntimeService.Instance.CurrentMatchData.GetSelectedRobot(alliance);
                    }

                    if (selectedRobot == null)
                    {
                        Debug.Log("No robot selected, trying to use PlayerPrefs");
                        selectedRobot = RobotLoader.Instance.LoadedRobots.FirstOrDefault(robotMetadata =>
                            robotMetadata.GetHashCode() ==
                            PlayerPrefs.GetInt($"{alliance}SelectedRobotKey",
                                RobotLoader.Instance.LoadedRobots[0].GetHashCode()));
                    }

                    if ((selectedRobot == null || selectedRobot.RobotPrefab == null) && robotOverride == null)
                    {
                        Debug.LogError("No robot selected or robot prefab is null.");
                        SceneManager.Instance.LoadScene("MainMenu", "CrossFade");
                        yield break;
                    }

                    // SpawnRobot(0, selectedRobot, alliance, singleplayerCameraMode);
                    SpawnRobot(0, robotOverride ?? selectedRobot, alliance, singleplayerCameraMode);

                    ConfigureSingleplayerCameras(singleplayerCameraMode, alliance);
                    break;
                case 1: // Multiplayer Mode
                    switch (PlayerPrefs.GetInt("MultiplayerMode", 0))
                    {
                        case 0: // 1v1 Mode
                            // In 1v1 mode, P1 should be Blue and P2 should be Red
                            var p1Alliance1v1 = PlayerPrefs.GetInt("P1Alliance", 0) == 0 ? Alliance.Blue : Alliance.Red;
                            var p2Alliance1v1 = PlayerPrefs.GetInt("P2Alliance", 1) == 0 ? Alliance.Blue : Alliance.Red;
                            
                            RobotMetadataSO p1Robot1v1 = null;
                            RobotMetadataSO p2Robot1v1 = null;

                            // Load P1 robot
                            var p1Hash1v1 = PlayerPrefs.GetInt("P1SelectedRobotKey", -1);
                            if (p1Hash1v1 != -1)
                            {
                                p1Robot1v1 = RobotLoader.Instance.LoadedRobots.FirstOrDefault(r => r.GetHashCode() == p1Hash1v1);
                            }
                            
                            // If not found, try MatchRuntimeService as fallback
                            if (p1Robot1v1 == null)
                            {
                                p1Robot1v1 = robotOverride ?? MatchRuntimeService.Instance.CurrentMatchData.GetSelectedRobot(p1Alliance1v1);
                            }

                            // Load P2 robot
                            var p2Hash1v1 = PlayerPrefs.GetInt("P2SelectedRobotKey", -1);
                            if (p2Hash1v1 != -1)
                            {
                                p2Robot1v1 = RobotLoader.Instance.LoadedRobots.FirstOrDefault(r => r.GetHashCode() == p2Hash1v1);
                            }
                            
                            // If not found, try MatchRuntimeService as fallback
                            if (p2Robot1v1 == null)
                            {
                                p2Robot1v1 = robotOverride ?? MatchRuntimeService.Instance.CurrentMatchData.GetSelectedRobot(p2Alliance1v1);
                            }

                            if (p1Robot1v1 == null || p1Robot1v1.RobotPrefab == null || p2Robot1v1 == null || p2Robot1v1.RobotPrefab == null)
                            {
                                Debug.LogError("One or both robots are not selected or their prefabs are null.");
                                SceneManager.Instance.LoadScene("MainMenu", "CrossFade");
                                yield break;
                            }

                            // Spawn P1 robot (typically Blue)
                            SpawnRobot(0, p1Robot1v1, p1Alliance1v1, multiplayerBlueCameraMode, "P1");
                            // Spawn P2 robot (typically Red)
                            SpawnRobot(0, p2Robot1v1, p2Alliance1v1, multiplayerRedCameraMode, "P2");

                            ConfigureMultiplayer1V1Cameras(multiplayerBlueCameraMode, multiplayerRedCameraMode);
                            break;
                        case 1: // 2v0 Mode
                            // In 2v0 mode, load robots by player (P1/P2) instead of alliance
                            var p1Alliance = PlayerPrefs.GetInt("P1Alliance", 0) == 0 ? Alliance.Blue : Alliance.Red;
                            var p2Alliance = PlayerPrefs.GetInt("P2Alliance", 1) == 0 ? Alliance.Blue : Alliance.Red;
                            
                            RobotMetadataSO p1Robot = null;
                            RobotMetadataSO p2Robot = null;

                            // Load P1 robot
                            var p1Hash = PlayerPrefs.GetInt("P1SelectedRobotKey", -1);
                            if (p1Hash != -1)
                            {
                                p1Robot = RobotLoader.Instance.LoadedRobots.FirstOrDefault(r => r.GetHashCode() == p1Hash);
                            }
                            
                            // If not found, try MatchRuntimeService as fallback
                            if (p1Robot == null)
                            {
                                p1Robot = robotOverride ?? MatchRuntimeService.Instance.CurrentMatchData.GetSelectedRobot(p1Alliance);
                            }

                            // Load P2 robot
                            var p2Hash = PlayerPrefs.GetInt("P2SelectedRobotKey", -1);
                            if (p2Hash != -1)
                            {
                                p2Robot = RobotLoader.Instance.LoadedRobots.FirstOrDefault(r => r.GetHashCode() == p2Hash);
                            }
                            
                            // If not found, try MatchRuntimeService as fallback
                            if (p2Robot == null)
                            {
                                p2Robot = robotOverride ?? MatchRuntimeService.Instance.CurrentMatchData.GetSelectedRobot(p2Alliance);
                            }

                            if (p1Robot == null || p1Robot.RobotPrefab == null || p2Robot == null || p2Robot.RobotPrefab == null)
                            {
                                Debug.LogError("One or both robots are not selected or their prefabs are null.");
                                SceneManager.Instance.LoadScene("MainMenu", "CrossFade");
                                yield break;
                            }

                            // Spawn P1 robot on their alliance
                            SpawnRobot(0, p1Robot, p1Alliance, multiplayerBlueCameraMode, "P1");
                            // Spawn P2 robot on their alliance
                            SpawnRobot(1, p2Robot, p2Alliance, multiplayerRedCameraMode, "P2");

                            ConfigureMultiplayer2V0Cameras(multiplayerBlueCameraMode, multiplayerRedCameraMode, p1Alliance);
                            break;
                        default:
                            Debug.LogError("Invalid multiplayer mode selected.");
                            break;
                    }

                    break;
                default:
                    Debug.LogError("Invalid game mode selected.");
                    break;
            }
        }

        private void SpawnRobot(int i, RobotMetadataSO robot, Alliance alliance,
            CameraMode cameraMode, string playerPrefix = "")
        {
            var robotPrefab = robot.RobotPrefab;
            
            // Check for alternate robot - use player prefix if provided (multiplayer), otherwise use global setting
            string alternateRobotKey = string.IsNullOrEmpty(playerPrefix) 
                ? "UseAlternateRobot" 
                : playerPrefix + "UseAlternateRobot";
            
            if (PlayerPrefs.GetInt(alternateRobotKey, 0) == 1 && robot.AlternateRobotPrefab != null)
            {
                robotPrefab = robot.AlternateRobotPrefab;
            }
            
            if (alliance == Alliance.Blue)
            {
                BlueSpawnedRobots[i] =
                    Instantiate(robotPrefab, blueSpawnPoints[i].position, blueSpawnPoints[i].rotation);
                BlueSpawnedRobots[i].transform.parent = transform;

                BlueRobotsModded[i] = robot.IsModded;

                var robotBase = BlueSpawnedRobots[i].GetComponent<RobotBase>();

                if (!robotBase)
                {
                    BlueSpawnedRobots[i].AddComponent<EmptyRobotBase>();
                    robotBase = BlueSpawnedRobots[i].GetComponent<RobotBase>();
                }

                robotBase.TeamNumber = robot.TeamNumber;
                robotBase.SetAlliance(alliance);
                robotBase.PreloadGamePiece = robot.RobotPreloadGamePiece;

                robotBase.IsFieldCentric = cameraMode != CameraMode.FirstPerson;

                robotBase.ThirdPersonCam = cameraMode == CameraMode.ThirdPerson
                    ? i == 0 ? blueThirdPersonCam : redThirdPersonCam
                    : null;
                robotBase.FirstPersonCam = cameraMode == CameraMode.FirstPerson
                    ? i == 0 ? blueFirstPersonCam : redFirstPersonCam
                    : null;
                robotBase.DriverStationCam = cameraMode == CameraMode.DriverStation
                    ? i == 0 ? blueDriverStationCam : multiplayerBlueDriverStationCam
                    : null;
            }
            else
            {
                RedSpawnedRobots[i] =
                    Instantiate(robotPrefab, redSpawnPoints[i].position, redSpawnPoints[i].rotation);
                RedSpawnedRobots[i].transform.parent = transform;
                
                RedRobotsModded[i] = robot.IsModded;

                var robotBase = RedSpawnedRobots[i].GetComponent<RobotBase>();

                if (!robotBase)
                {
                    RedSpawnedRobots[i].AddComponent<EmptyRobotBase>();
                    robotBase = RedSpawnedRobots[i].GetComponent<RobotBase>();
                }

                robotBase.TeamNumber = robot.TeamNumber;
                robotBase.SetAlliance(alliance);
                robotBase.PreloadGamePiece = robot.RobotPreloadGamePiece;

                robotBase.IsFieldCentric = cameraMode != CameraMode.FirstPerson;

                robotBase.ThirdPersonCam = cameraMode == CameraMode.ThirdPerson
                    ? i == 0 ? redThirdPersonCam : blueThirdPersonCam
                    : null;
                robotBase.FirstPersonCam = cameraMode == CameraMode.FirstPerson
                    ? i == 0
                        ? redFirstPersonCam
                        : blueFirstPersonCam
                    : null;
                robotBase.DriverStationCam = cameraMode == CameraMode.DriverStation
                    ? i == 0 ? redDriverStationCam : multiplayerRedDriverStationCam
                    : null;
            }

            listener.enabled = false;
        }

        private void ConfigureSingleplayerCameras(CameraMode cameraMode, Alliance alliance)
        {
            blueMainCamera.gameObject.SetActive(alliance == Alliance.Blue);
            redMainCamera.gameObject.SetActive(alliance == Alliance.Red);

            switch (cameraMode)
            {
                case CameraMode.ThirdPerson: // Third Person Camera
                    blueThirdPersonCam.gameObject.SetActive(alliance == Alliance.Blue);
                    redThirdPersonCam.gameObject.SetActive(alliance == Alliance.Red);
                    if (alliance == Alliance.Blue)
                    {
                        blueThirdPersonCam.SetCameraTarget(BlueSpawnedRobots[0].transform);
                    }
                    else
                    {
                        redThirdPersonCam.SetCameraTarget(RedSpawnedRobots[0].transform);
                    }

                    break;
                case CameraMode.FirstPerson: // First Person Camera
                    blueFirstPersonCam.gameObject.SetActive(alliance == Alliance.Blue);
                    redFirstPersonCam.gameObject.SetActive(alliance == Alliance.Red);
                    if (alliance == Alliance.Blue)
                    {
                        blueFirstPersonCam.SetCameraTarget(BlueSpawnedRobots[0].transform);
                    }
                    else
                    {
                        redFirstPersonCam.SetCameraTarget(RedSpawnedRobots[0].transform);
                    }

                    break;
                case CameraMode.DriverStation: // Driver Station Camera
                    blueDriverStationCam.gameObject.SetActive(alliance == Alliance.Blue);
                    redDriverStationCam.gameObject.SetActive(alliance == Alliance.Red);
                    if (alliance == Alliance.Blue)
                    {
                        blueDriverStationCam.SetCameraTarget(BlueSpawnedRobots[0].transform);
                    }
                    else
                    {
                        redDriverStationCam.SetCameraTarget(RedSpawnedRobots[0].transform);
                    }

                    break;
                default:
                    Debug.LogError("Invalid camera mode selected.");
                    break;
            }
        }

        private void ConfigureMultiplayer1V1Cameras(CameraMode blueCameraMode, CameraMode redCameraMode)
        {
            blueMainCamera.gameObject.SetActive(true);
            redMainCamera.gameObject.SetActive(true);

            blueMainCamera.SetSplitScreen(Alliance.Blue);
            redMainCamera.SetSplitScreen(Alliance.Red);

            switch (blueCameraMode)
            {
                case CameraMode.ThirdPerson: // Third Person Camera
                    blueThirdPersonCam.gameObject.SetActive(true);
                    blueThirdPersonCam.SetCameraTarget(BlueSpawnedRobots[0].transform);
                    break;
                case CameraMode.FirstPerson: // First Person Camera
                    blueFirstPersonCam.gameObject.SetActive(true);
                    blueFirstPersonCam.SetCameraTarget(BlueSpawnedRobots[0].transform);
                    break;
                case CameraMode.DriverStation: // Driver Station Camera
                    blueDriverStationCam.gameObject.SetActive(true);
                    blueDriverStationCam.SetCameraTarget(BlueSpawnedRobots[0].transform);
                    break;
                default:
                    Debug.LogError("Invalid camera mode selected.");
                    break;
            }

            switch (redCameraMode)
            {
                case CameraMode.ThirdPerson: // Third Person Camera
                    redThirdPersonCam.gameObject.SetActive(true);
                    redThirdPersonCam.SetCameraTarget(RedSpawnedRobots[0].transform);
                    break;
                case CameraMode.FirstPerson: // First Person Camera
                    redFirstPersonCam.gameObject.SetActive(true);
                    redFirstPersonCam.SetCameraTarget(RedSpawnedRobots[0].transform);
                    break;
                case CameraMode.DriverStation: // Driver Station Camera
                    redDriverStationCam.gameObject.SetActive(true);
                    redDriverStationCam.SetCameraTarget(RedSpawnedRobots[0].transform);
                    break;
                default:
                    Debug.LogError("Invalid camera mode selected.");
                    break;
            }
        }

        private void ConfigureMultiplayer2V0Cameras(CameraMode blueCameraMode, CameraMode redCameraMode,
            Alliance alliance)
        {
            blueMainCamera.gameObject.SetActive(true);
            redMainCamera.gameObject.SetActive(true);

            blueMainCamera.SetSplitScreen(Alliance.Blue);
            redMainCamera.SetSplitScreen(Alliance.Red);

            switch (blueCameraMode)
            {
                case CameraMode.ThirdPerson:
                    blueThirdPersonCam.gameObject.SetActive(true);
                    blueThirdPersonCam.SetCameraTarget(alliance == Alliance.Blue
                        ? BlueSpawnedRobots[0].transform
                        : RedSpawnedRobots[1].transform);
                    if (alliance == Alliance.Red)
                    {
                        // preserve any runtime 180� flip when setting base yaw
                        if (blueThirdPersonCam != null)
                        {
                            float desiredYaw = 90f;
                            float currentYaw = blueThirdPersonCam.transform.eulerAngles.y;
                            float delta = Mathf.DeltaAngle(currentYaw, desiredYaw);
                            float applyYaw = Mathf.Abs(delta) > 90f ? desiredYaw + 180f : desiredYaw;
                            blueThirdPersonCam.transform.eulerAngles = new Vector3(
                                blueThirdPersonCam.transform.eulerAngles.x, applyYaw, 0);
                        }
                    }

                    break;
                case CameraMode.FirstPerson:
                    blueFirstPersonCam.gameObject.SetActive(true);
                    blueFirstPersonCam.SetCameraTarget(alliance == Alliance.Blue
                        ? BlueSpawnedRobots[0].transform
                        : RedSpawnedRobots[1].transform);
                    break;
                case CameraMode.DriverStation:
                    if (alliance == Alliance.Blue)
                    {
                        blueDriverStationCam.gameObject.SetActive(true);
                        blueDriverStationCam.SetCameraTarget(BlueSpawnedRobots[0].transform);
                    }
                    else
                    {
                        multiplayerRedDriverStationCam.gameObject.SetActive(true);
                        multiplayerRedDriverStationCam.SetCameraTarget(RedSpawnedRobots[1].transform);
                    }

                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(blueCameraMode), blueCameraMode, null);
            }

            switch (redCameraMode)
            {
                case CameraMode.ThirdPerson:
                    redThirdPersonCam.gameObject.SetActive(true);
                    redThirdPersonCam.SetCameraTarget(alliance == Alliance.Red
                        ? RedSpawnedRobots[0].transform
                        : BlueSpawnedRobots[1].transform);
                    if (alliance == Alliance.Blue)
                    {
                        // preserve any runtime 180� flip when setting base yaw
                        if (redThirdPersonCam != null)
                        {
                            float desiredYaw = -90f;
                            float currentYaw = redThirdPersonCam.transform.eulerAngles.y;
                            float delta = Mathf.DeltaAngle(currentYaw, desiredYaw);
                            float applyYaw = Mathf.Abs(delta) > 90f ? desiredYaw + 180f : desiredYaw;
                            redThirdPersonCam.transform.eulerAngles = new Vector3(
                                redThirdPersonCam.transform.eulerAngles.x, applyYaw, 0);
                        }
                    }

                    break;
                case CameraMode.FirstPerson:
                    redFirstPersonCam.gameObject.SetActive(true);
                    redFirstPersonCam.SetCameraTarget(alliance == Alliance.Red
                        ? RedSpawnedRobots[0].transform
                        : BlueSpawnedRobots[1].transform);
                    break;
                case CameraMode.DriverStation:
                    if (alliance == Alliance.Red)
                    {
                        redDriverStationCam.gameObject.SetActive(true);
                        redDriverStationCam.SetCameraTarget(RedSpawnedRobots[0].transform);
                    }
                    else
                    {
                        multiplayerBlueDriverStationCam.gameObject.SetActive(true);
                        multiplayerBlueDriverStationCam.SetCameraTarget(BlueSpawnedRobots[1].transform);
                    }

                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(redCameraMode), redCameraMode, null);
            }
        }
    }
}