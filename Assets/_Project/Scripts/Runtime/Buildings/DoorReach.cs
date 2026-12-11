using System.Collections.Generic;
using SyntyGame.Interaction;
using UnityEngine;

namespace SyntyGame.World
{
    /// <summary>
    /// A trigger in a garage doorway that hands E on to its roll-up door while the door is up (the panel is then
    /// overhead, out of reach of the look ray). The door turns it on and off; it takes no hits.
    /// </summary>
    public class DoorReach : MonoBehaviour, IInteractable
    {
        public ModularDoor door;

        public string Status => door != null ? door.Status : null;

        public void GetActions(IInteractor who, List<InteractAction> into)
        {
            if (door != null) door.GetActions(who, into);
        }
    }
}
