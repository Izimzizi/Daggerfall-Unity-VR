using BepInEx;
using DaggerfallWorkshop;
using DaggerfallWorkshop.AudioSynthesis.Synthesis;
using DaggerfallWorkshop.Game;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using static DaggerfallWorkshop.Game.InputManager;
using UnityEngine;
using UnityEngine.UI;

namespace DFUVR
{
    //This class just stores alot of (semi-)important static/global variables
    //I created this class to make things a bit more organized
    public class Var : MonoBehaviour
    {
        //Axis1: Horizontal
        //Axis2: Vertical
        //Axis3: Left&Right Trigger->-1=Left, +1=Right
        //Axis4: Right Stick Horizontal
        //Axis5: Right Stick Vertical
        //axis 11: left controller grip
        //axis 12: right controller grip

        public static List<Actions> actionList = new List<Actions>();
        public static Slot slot1;

        public static int debugInt2 = 0;
        public static bool isFirst = true;
        public static Camera VRCamera;
        public static bool charControllerCalibrated=false;
        public static bool isCalibrated=false;
        public static bool uiActive = true;
        // Vertical resolution of the VR UI render texture (Settings.txt line 9); width follows the screen aspect
        public static int uiTextureHeight = 1440;
        // Extra laser pitch in degrees on top of the controller's tip pose (Settings.txt line 10, set in calibration)
        public static float laserPitchOffset = 0f;
        // Settings line 18: the menu laser's aim is smoothed (SPC.SmoothAim), the Player page's Laser Smoothing
        public static bool laserSmoothing = true;
        public static double heightOffset;
        public static Vector3 sheathOffset;

        public static bool leftHanded;
        

        public static GameObject sphereObject;
        //Default Bindings
        public static KeyCode gripButton = KeyCode.JoystickButton5;
        //public static KeyCode gripButton = KeyCode.JoystickButton5;
        public static KeyCode indexButton = KeyCode.Joystick2Button15;
        public static KeyCode rStickButton = KeyCode.JoystickButton9;
        public static KeyCode acceptButton = KeyCode.JoystickButton1;
        public static KeyCode jumpButton = KeyCode.JoystickButton9;
        public static KeyCode cancelButton = KeyCode.JoystickButton0;
        public static KeyCode left1Button = KeyCode.JoystickButton2;
        public static KeyCode left2Button = KeyCode.JoystickButton3;
        public static KeyCode lStickButton = KeyCode.JoystickButton8;
        public static KeyCode lGripButton = KeyCode.JoystickButton4;

        public static bool isNotOculus=false;

        public static string lThumbStickHorizontal = "Axis1";
        public static string lThumbStickVertical = "Axis2";
        public static string triggers = "Axis3";
        public static string rThumbStickHorizontal = "Axis4";
        public static string rThumbStickVertical = "Axis5";
        public static string placeholder=null;
        // The first-start welcome is still to be shown (Settings.txt line 5; VRSettingsWindow.Welcoming)
        public static bool fStartMenu = false;
        // The VR rig's scale (Settings.txt line 13): above 1 the player is bigger, so their eyes reach the
        // character's while their feet stay on the floor (ControllerPatch.FitToCharacter)
        public static float worldScale = 1f;
        public const float MinWorldScale = 0.6f, MaxWorldScale = 1.6f;

        public static Camera mainCamera;
        public static Camera uiCamera;
        public static GameObject rightHand;
        public static GameObject leftHand;
        public static Camera handCam;
        public static GameObject body;
        public static WeaponManager weaponManager;
        public static ClimbingMotor climbingMotor;
        public static GameObject VRParent;
        public static GameObject debugSphere;

        public static Dictionary<WeaponTypes, HandObject> handObjects = new Dictionary<WeaponTypes, HandObject>();
        public static Dictionary<string, HandObject> handObjectsByName = new Dictionary<string, HandObject>();
        public static GameObject weaponObject;          // held in the main hand (or on the sheath)
        public static GameObject offHandWeaponObject;   // held in the off hand: a second weapon, the bow or a shield
        public static string currentWeaponName;

        public static GameObject sheathObject;

        public static int connectedJoysticks;


        public static float scrollSpeed = 2;

        public static float active;

        public static bool started;

        public static int debugInt;
        public static int controllerAmount;
        public static int calibrationInt;
        public static bool smoothTurn;
        public static bool noTurn;
        public static bool toggleRun=false;

        public static bool rTriggerDone;
        public static bool lTriggerDone;
        public static bool snapDone;
        public static float lastSnapTime;
        public static float snapCooldown = 0.45f;
        public static float crouchCooldown = 0.45f;
        public static float lastCrouchTime;

        public static GameObject playerGameObject;
        public static CharacterController characterController=null;

        public static volatile bool skyboxToggle = true;
        //Load weapon and other models from the Asset bundles
        public static void InitModels()
        {
            HandObjectLoadList.LoadAllHandObjects(handObjects, handObjectsByName);

            characterController = GameObject.Find("PlayerAdvanced").GetComponent<CharacterController>();
        }

        //Initializes player height, bindings, sheath position, initial spawn menu and headset refresh rate 
        public static void Initialize()
        {
            started = false;
            Debug.Log("Reading Controller Settings");
            string filePath = Path.Combine(Paths.PluginPath, "Settings.txt");
            

            try //to read the Settings.txt file
            {
                string fileContent = FileReader.ReadFromFile(filePath);
                string[] lines = fileContent.Split('\n');
                Debug.Log(lines[2].Trim());
                //using only a bool makes the settings file too hard to understand for most people
                //bool.TryParse(lines[6], out leftHanded);
                if (lines[6].Trim() == "left") { Var.leftHanded = true; }

                //Set the bindings to the default Oculus Touch bindings
                //This is not necessary. The default values are already set up for the Touch Controllers
                //only if the player ist left handed, change the grip buttons
                if (lines[2].Trim() == "Oculus/Meta")
                {
                    if (Var.leftHanded)
                    {
                        gripButton = KeyCode.JoystickButton4;

                    }
                    else
                    {
                        gripButton = KeyCode.JoystickButton5;
                    }
                    //    gripButton = KeyCode.Joystick2Button5;
                    //    indexButton = KeyCode.Joystick2Button15;
                    //    acceptButton = KeyCode.JoystickButton1;
                    //    jumpButton = KeyCode.JoystickButton9;
                    //    cancelButton = KeyCode.JoystickButton0;
                    //    left1Button = KeyCode.JoystickButton2;
                    //    left2Button = KeyCode.JoystickButton3;
                    //    Plugin.LoggerInstance.LogInfo("Set bindings for Oculus Touch.");

                }
                //Set the bindings to the default HTC Vive Wand bindings
                if (lines[2].Trim() == "HTC Vive Wands")
                {
                    left2Button = KeyCode.JoystickButton4;
                    left1Button = KeyCode.JoystickButton2;
                    gripButton = KeyCode.JoystickButton5;
                    indexButton = KeyCode.JoystickButton15;
                    acceptButton = KeyCode.JoystickButton0;

                    jumpButton = KeyCode.JoystickButton9;
                    rStickButton = KeyCode.JoystickButton9;
                    lStickButton = KeyCode.JoystickButton8;
                    cancelButton = KeyCode.JoystickButton0;
                    lGripButton = KeyCode.Quote;
                    //lGripButton = KeyCode.JoystickButton4;

                }
                //FOr everything else, we try to let Unity figure it out. Doesn't work very well though and manual controller profiles are necessary for a playable experience
                else if (lines[2].Trim() == "Other")
                {
                    isNotOculus = true;

                    gripButton = KeyCode.Quote;
                    indexButton = KeyCode.Quote;
                    acceptButton = KeyCode.Quote;
                    cancelButton = KeyCode.Quote;
                    jumpButton = KeyCode.Quote;
                    rStickButton = KeyCode.Quote;
                    left1Button = KeyCode.Quote;
                    left2Button = KeyCode.Quote;
                    lStickButton = KeyCode.Quote;
                    lGripButton = KeyCode.Quote;

                    Plugin.LoggerInstance.LogInfo(gripButton.ToString());


                }
                // Settings.txt's refresh rate is only the fallback for when the headset reports none (HeadsetRate)
                float targetTimeStep;
                try 
                {
                    fileContent = FileReader.ReadFromFile(filePath);
                    //lines = fileContent.Split('\n');
                    Debug.Log("Line1:" + lines[0].Trim());
                    Debug.Log("Line2:" + lines[1].Trim());
                    Var.heightOffset = float.Parse(lines[0].Trim(),CultureInfo.InvariantCulture);
                    Plugin.LoggerInstance.LogInfo(Var.heightOffset);
                    targetTimeStep = 1f / float.Parse(lines[1].Trim());
                    Plugin.LoggerInstance.LogInfo(targetTimeStep);

                }
                catch (Exception e)//if it doesn't work, set it to an emergency default value
                {
                    Plugin.LoggerInstance.LogError("Made a fucky wucky while reading the file, oopsie! Error: " + e);
                    targetTimeStep = 1f / 90f;
                }
                try
                {
                    //deprecated. Should remove all occurences of ReadAxis when I have time.
                    ReadAxis();
                }
                catch
                {
                    //deprecated. Was used for the old Unity Input system, however I have since switched to the Unity XR input system for the Joysticks/Touchpads
                    Plugin.LoggerInstance.LogError("Failed to initialize controller axis. Returning to defaults");
                    lThumbStickHorizontal = "Axis1";
                    lThumbStickVertical = "Axis2";
                    triggers = "Axis3";
                    rThumbStickHorizontal = "Axis4";
                    rThumbStickVertical = "Axis5";
                    placeholder = null;

                }
                HeadsetRate.Fallback = 1f / targetTimeStep;
                HeadsetRate.Apply();

                string rawLine3 = lines[3].Trim();
                Plugin.LoggerInstance.LogInfo(rawLine3);
                string[] sheathVector = rawLine3.Split(',');
                float x = float.Parse(sheathVector[0], CultureInfo.InvariantCulture);
                float y = float.Parse(sheathVector[1], CultureInfo.InvariantCulture);
                float z = float.Parse(sheathVector[2], CultureInfo.InvariantCulture);
                Plugin.LoggerInstance.LogInfo(x);
                Var.sheathOffset=new Vector3(x,y,z);
                bool.TryParse(lines[5], out fStartMenu);
                //bool.TryParse(lines[6],out leftHanded);
                Plugin.LoggerInstance.LogInfo("Offsett: "+Var.sheathOffset.ToString());
                if (lines[7].Trim() == "smooth") { Var.smoothTurn = true;}
                Plugin.LoggerInstance.LogInfo("Smooth turn: "+Var.smoothTurn);
                if (lines[7].Trim() == "none") { Var.noTurn = true; }
                // Shipped default is toggle run; a missing or blank line (older settings files) keeps it
                if (!bool.TryParse(lines.Length > 8 ? lines[8].Trim() : "", out toggleRun))
                    toggleRun = true;
                Plugin.LoggerInstance.LogInfo("Toggle run: " + toggleRun);

                // Optional lines added later. Settings files from older versions don't have them, so default quietly.
                int parsedHeight;
                if (lines.Length > 9 && int.TryParse(lines[9].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedHeight) && parsedHeight > 0)
                    uiTextureHeight = parsedHeight;
                Plugin.LoggerInstance.LogInfo("UI texture height: " + uiTextureHeight);
                float parsedPitch;
                if (lines.Length > 10 && float.TryParse(lines[10].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out parsedPitch))
                    laserPitchOffset = parsedPitch;
                Plugin.LoggerInstance.LogInfo("Laser pitch offset: " + laserPitchOffset);
                bool parsed3D;
                if (lines.Length > 11 && bool.TryParse(lines[11].Trim(), out parsed3D))
                    Panel3D.On = parsed3D;
                Plugin.LoggerInstance.LogInfo("3D menus: " + Panel3D.On);
                if (lines.Length > 12 && !string.IsNullOrEmpty(lines[12].Trim()))
                    ItemVoxels.Options = lines[12];
                Plugin.LoggerInstance.LogInfo("3D items: " + ItemVoxels.Options);
                float parsedScale;
                if (lines.Length > 13 && float.TryParse(lines[13].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out parsedScale)
                    && parsedScale >= MinWorldScale && parsedScale <= MaxWorldScale)
                    worldScale = parsedScale;
                Plugin.LoggerInstance.LogInfo("World scale: " + worldScale.ToString("0.00", CultureInfo.InvariantCulture));
                int parsedDots;
                if (lines.Length > 14 && int.TryParse(lines[14].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedDots)
                    && parsedDots >= 1 && parsedDots <= TravelMapVR.MaxDotSize)
                    TravelMapVR.DotSize = parsedDots;
                int parsedSamples;
                if (lines.Length > 15 && int.TryParse(lines[15].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedSamples)
                    && Antialiasing.Valid(parsedSamples))
                    Antialiasing.Samples = parsedSamples;
                if (lines.Length > 16 && !string.IsNullOrEmpty(lines[16].Trim()))
                    Antialiasing.Options = lines[16];
                bool parsedTrees;
                if (lines.Length > 17 && bool.TryParse(lines[17].Trim(), out parsedTrees))
                    VRShaders.TreesFaceYou = parsedTrees;
                bool parsedSmoothing;
                if (lines.Length > 18 && bool.TryParse(lines[18].Trim(), out parsedSmoothing))
                    laserSmoothing = parsedSmoothing;
                if (lines.Length > 19 && !string.IsNullOrEmpty(lines[19].Trim()))
                    ConsolePose.Options = lines[19];
                bool parsedLaser;
                if (lines.Length > 20 && bool.TryParse(lines[20].Trim(), out parsedLaser))
                    MenuLaser.Always = parsedLaser;
                Plugin.LoggerInstance.LogInfo("Anti-aliasing options: " + Antialiasing.Options);
                Antialiasing.Apply();


            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogError("Error: "+e.Message);
                return;
            }
        }
        // Settings.txt's lines, padded to every known line; a line missing from an older file gets its current value
        static string[] ReadSettingsLines(string filePath)
        {
            string[] lines = File.ReadAllLines(filePath);
            if (lines.Length < 21)
            {
                string[] padded = new string[21];
                lines.CopyTo(padded, 0);
                lines = padded;
            }
            string[] current = { null, null, null, null, null, "false", Var.leftHanded ? "left" : "right",
                TurnSetting, toggleRun ? "true" : "false",
                uiTextureHeight.ToString(CultureInfo.InvariantCulture), laserPitchOffset.ToString("0.##", CultureInfo.InvariantCulture),
                Panel3D.On ? "true" : "false", ItemVoxels.Options, worldScale.ToString("0.###", CultureInfo.InvariantCulture),
                TravelMapVR.DotSize.ToString(CultureInfo.InvariantCulture), Antialiasing.Samples.ToString(CultureInfo.InvariantCulture),
                Antialiasing.Options, VRShaders.TreesFaceYou ? "true" : "false", laserSmoothing ? "true" : "false",
                ConsolePose.Options, MenuLaser.Always ? "true" : "false" };
            for (int i = 0; i < lines.Length && i < current.Length; i++)
            {
                if (string.IsNullOrEmpty(lines[i]) && current[i] != null)
                    lines[i] = current[i];
            }
            return lines;
        }

        static string TurnSetting { get { return Var.noTurn ? "none" : Var.smoothTurn ? "smooth" : "snap"; } }

        //THis saves the players height in Settings.txt. Gets called after exiting calibration mode
        public static void SaveHeight()
        {
            string filePath = Path.Combine(Paths.PluginPath, "Settings.txt");
            string[] lines = ReadSettingsLines(filePath);

            lines[0] = string.Format(CultureInfo.InvariantCulture,"{0}", Var.heightOffset);//Var.heightOffset.ToString();
            if (Var.sphereObject != null)
                lines[3] = string.Format(CultureInfo.InvariantCulture, "{0},{1},{2}", Var.sphereObject.transform.localPosition.x, Var.sphereObject.transform.localPosition.y, Var.sphereObject.transform.localPosition.z);//Var.sphereObject.transform.localPosition.ToString();//Var.sheathOffset.ToString();
            lines[4] = connectedJoysticks.ToString();
            lines[10] = laserPitchOffset.ToString("0.##", CultureInfo.InvariantCulture);
            lines[13] = worldScale.ToString("0.###", CultureInfo.InvariantCulture);

            File.WriteAllLines(filePath, lines);
        }

        // Switches the main hand while playing: which hand is dominant (VRControls), which hand's label the
        // sheath and body slots check, and which hand activates (PlayerActivate's camera); the laser
        // already follows each hand. Saved straight away.
        public static void SetMainHand(bool left)
        {
            leftHanded = left;
            if (rightHand != null && leftHand != null)
            {
                HandLabel rightLabel = rightHand.GetComponent<HandLabel>(), leftLabel = leftHand.GetComponent<HandLabel>();
                if (rightLabel != null) rightLabel.rightHand = !left;
                if (leftLabel != null) leftLabel.rightHand = left;
                GameObject main = left ? leftHand : rightHand;
                if (handCam == null || handCam.gameObject != main)
                {
                    if (handCam != null) UnityEngine.Object.Destroy(handCam);
                    handCam = main.AddComponent<Camera>();
                    handCam.stereoTargetEye = StereoTargetEyeMask.None;
                    handCam.enabled = false;   // never draws, see SpawnHands
                }
            }
            SaveOptions();
            Plugin.LoggerInstance.LogInfo("Main hand: " + (left ? "left" : "right"));
        }

        // Saves the options the VR settings window changes: first-start done, main hand, turning, toggle run, 3D menus, how items show, the travel map's dots, anti-aliasing and trees facing you (line 9 is written back as it is)
        public static void SaveOptions()
        {
            try
            {
                string filePath = Path.Combine(Paths.PluginPath, "Settings.txt");
                string[] lines = ReadSettingsLines(filePath);
                lines[5] = fStartMenu ? "true" : "false";
                lines[6] = leftHanded ? "left" : "right";
                lines[7] = TurnSetting;
                lines[8] = toggleRun ? "true" : "false";
                lines[11] = Panel3D.On ? "true" : "false";
                lines[12] = ItemVoxels.Options;
                lines[14] = TravelMapVR.DotSize.ToString(CultureInfo.InvariantCulture);
                lines[15] = Antialiasing.Samples.ToString(CultureInfo.InvariantCulture);
                lines[16] = Antialiasing.Options;
                lines[17] = VRShaders.TreesFaceYou ? "true" : "false";
                lines[18] = laserSmoothing ? "true" : "false";
                lines[19] = ConsolePose.Options;
                lines[20] = MenuLaser.Always ? "true" : "false";
                File.WriteAllLines(filePath, lines);
            }
            catch (Exception e)
            {
                Plugin.LoggerInstance.LogError("Saving settings failed: " + e.Message);
            }
        }
        //deprecated. Ignore.
        public static void SaveAxis()
        {
            string filePath = Path.Combine(Paths.PluginPath, "Axis.txt");
            string[] lines = File.ReadAllLines(filePath);

            lines[0] = string.Format(CultureInfo.InvariantCulture, "Joystick{0}Axis1", Var.lThumbStickHorizontal);
            lines[1] = string.Format(CultureInfo.InvariantCulture, "Joystick{0}Axis2", Var.lThumbStickVertical);
            lines[2] = string.Format(CultureInfo.InvariantCulture, "Axis{0}", Var.rThumbStickHorizontal);
            lines[3] = string.Format(CultureInfo.InvariantCulture, "Axis{0}", Var.rThumbStickVertical);
            lines[4] = string.Format(CultureInfo.InvariantCulture, "Axis{0}", Var.triggers);
            File.WriteAllLines(filePath, lines);

        }
        //deprecated. Ignore.
        static void ReadAxis()
        {
            //string filePath = Path.Combine(Paths.PluginPath, "Axis.txt");
            //string[] lines = File.ReadAllLines(filePath);

            //Var.lThumbStickHorizontal = lines[0];
            //Var.lThumbStickVertical = lines[1];
            //Var.rThumbStickHorizontal = lines[2];
            //Var.rThumbStickVertical = lines[3];
            //Var.triggers = lines[4];

        }
        //Gets all connected Gamepads. Deprecated.
        static int GetConnectedGamepadsCount()
        {
            string[] joystickNames = Input.GetJoystickNames();
            Plugin.LoggerInstance.LogInfo("joystickNames.Length");
            int count = 0;

            foreach (string name in joystickNames)
            {
                Plugin.LoggerInstance.LogInfo(name);
                if (!string.IsNullOrEmpty(name))
                {
                    count++;
                }
            }

            return count;
        }
        //static void InternalGetJoystick()
        //{
        //    connectedJoysticks = GetConnectedGamepadsCount();
        //    Plugin.LoggerInstance.LogInfo("Connected Joysticks: " + connectedJoysticks.ToString() + " Previous: " + controllerAmount);
        //    if (connectedJoysticks != controllerAmount)
        //    {
        //        Var.fStartMenu = true;
        //    }
        //}
        //public static IEnumerator WaitForInitialization()
        //{
        //    yield return new WaitForEndOfFrame(); // Or WaitForSeconds(0.5f) if needed
        //    string[] joystickNames = Input.GetJoystickNames();
        //    Debug.Log("Connected gamepads: " + joystickNames.Length);
        //}

    }



}