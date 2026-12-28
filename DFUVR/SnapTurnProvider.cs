using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.XR;

namespace DFUVR
{
    public class SnapTurnProvider
    {
        // Degrees a second
        const float SmoothSpeed = 144f;

        //positive
        public static bool SnapRight()
        {
            //if (!Var.snapDone && Input.GetAxis("Axis4") >= 0.7f)
            //{
            //    Var.snapDone = true;
            //    return true;

            //}
            //if (Var.snapDone && Input.GetAxis("Axis4") <= 0.25f)
            //{
            //    Var.snapDone = false;
            //    return false;
            //}

            //return false;

            float inputX = VRControls.Turn.x;


            if (!Var.snapDone && inputX >= 0.7f)
            {
                Var.snapDone = true;
                return true;

            }
            if (Var.snapDone && inputX <= 0.25f)
            {
                Var.snapDone = false;
                return false;
            }

            return false;

        }

        //negative
        public static bool SnapLeft()
        {
            float inputX = VRControls.Turn.x;

            if (!Var.snapDone && inputX <= -0.7f)
            {
                Var.snapDone = true;
                return true;

            }
            if (Var.snapDone && inputX >= -0.25f)
            {
                Var.snapDone = false;
                return false;
            }
            return false;
            //if (!Var.snapDone && Input.GetAxis("Axis4") <= -0.7f)
            //{
            //    Var.snapDone = true;
            //    return true;

            //}
            //if (Var.snapDone && Input.GetAxis("Axis4") >= -0.25f)
            //{
            //    Var.snapDone = false;
            //    return false;
            //}
            //return false;

        }
        public static void Snap()
        {
            if (!Var.noTurn)
            {
                if (!Var.smoothTurn)
                {
                    if (SnapRight())
                    {
                        if (!(Time.time - Var.lastSnapTime < Var.snapCooldown))
                        {
                            try
                            {
                                Var.characterController.gameObject.transform.Rotate(0, 45, 0);
                                //GameObject.Find("VRParent").transform.Rotate(0, 45, 0);
                                Var.lastSnapTime = Time.time;

                                //experimental sheath fix:
                                BodyRotationController bodyRotationController = Var.characterController.GetComponent<BodyRotationController>();
                                if (bodyRotationController != null)
                                {
                                    bodyRotationController.ResetLastRotationY();
                                }
                            }
                            catch (Exception e) { Debug.LogException(e); }
                        }
                    }
                    if (SnapLeft())
                    {
                        if (!(Time.time - Var.lastSnapTime < Var.snapCooldown))
                        {
                            try
                            {
                                Var.characterController.gameObject.transform.Rotate(0, -45, 0);
                                //GameObject.Find("VRParent").transform.Rotate(0, -45, 0);
                                Var.lastSnapTime = Time.time;
                                //experimental sheath fix:
                                BodyRotationController bodyRotationController = Var.characterController.GetComponent<BodyRotationController>();
                                if (bodyRotationController != null)
                                {
                                    bodyRotationController.ResetLastRotationY();
                                }
                            }
                            catch (Exception e) { Debug.LogException(e); }
                        }
                    }
                }
                else
                {
                    // As fast whatever the headset's rate (it was 2 degrees a frame: this is that at 72 Hz)
                    float inputX = VRControls.Turn.x;
                    if (Mathf.Abs(inputX) >= 0.7f)
                        Var.characterController.gameObject.transform.Rotate(0, Mathf.Sign(inputX) * SmoothSpeed * Time.deltaTime, 0);
                }
            }

        }


    }
}
