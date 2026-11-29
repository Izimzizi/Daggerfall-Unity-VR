using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace DFUVR
{
    public class KeyboardController : MonoBehaviour
    {
        void Start()
        {
            Button[] buttons = Var.keyboard.GetComponentsInChildren<Button>();
            foreach (Button button in buttons)
            {

                button.onClick.AddListener(() =>
                {

                    Var.keyboard.GetComponent<KeyboardController>().Add(button.name);
                });
            }
        }

        // Keys go straight into DFU (see VRKeyboardInput), not through the OS
        public void Add(string x)
        {
            if (!VRKeyboardInput.Enqueue(x))
                Plugin.LoggerInstance.LogInfo("Not a valid key: " + x);
        }
    }
}
