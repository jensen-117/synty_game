using System.Collections.Generic;
using SyntyGame.Interaction;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// A hinged door leaf in a modular house. Sits on the leaf itself (the child of the door piece whose
    /// pivot is the hinge). Call <see cref="Toggle"/> from interaction code; for now it just swings
    /// straight to open or shut.
    /// </summary>
    public class ModularDoor : MonoBehaviour, IInteractable
    {
        [Tooltip("Yaw added to the closed rotation when open. Negative swings towards the piece's -Z side.")]
        public float openYaw = 90f;
        public bool isOpen;
        [SerializeField, HideInInspector] Quaternion closedRotation = Quaternion.identity;
        [SerializeField, HideInInspector] bool initialised;

        /// <summary>Records the current rotation as "closed". Call once after the house is assembled.</summary>
        public void Init(float openYawDegrees, bool startOpen)
        {
            closedRotation = transform.localRotation;
            initialised = true;
            openYaw = openYawDegrees;
            SetOpen(startOpen);
        }

        public void Toggle() => SetOpen(!isOpen);

        public string Status => null;

        public void GetActions(IInteractor who, List<InteractAction> into) =>
            into.Add(new InteractAction(KeyCode.E, isOpen ? "Close door" : "Open door", 0f, _ => Toggle()));

        public void SetOpen(bool open)
        {
            if (!initialised) { closedRotation = transform.localRotation; initialised = true; }
            isOpen = open;
            transform.localRotation = open ? closedRotation * Quaternion.Euler(0f, openYaw, 0f) : closedRotation;
        }
    }
}
