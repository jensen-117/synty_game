using SyntyGame.Player;
using UnityEngine;

namespace SyntyGame.Zombies
{
    /// <summary>
    /// Play as Zombie (F2 from the survivor): puts a zombie body where the survivor stands and gives you its
    /// controls, to try every clip and reaction by hand before an AI drives them. F2 again goes back to the
    /// survivor and leaves the zombie standing there, so it doubles as a practice dummy.
    /// </summary>
    public static class ZombiePlay
    {
        public static int variantIndex = -1, styleIndex;
        static PlayerController survivor;
        static ZombieKeyboardBrain brain;

        public static bool Active => brain != null;

        public static void Toggle(PlayerController player)
        {
            if (Active) { Exit(); return; }
            var roster = ZombieRoster.Load();
            var anims = ZombieAnimSet.Load();
            if (roster == null || anims == null || roster.variants.Count == 0 || anims.styles.Length == 0)
            {
                Debug.Log("[Zombies] Play as Zombie needs SyntyGame/Zombies/Build Zombie Roster and Gallery and SyntyGame/Zombies/Build Zombie Body first.");
                return;
            }
            survivor = player;
            if (variantIndex < 0) variantIndex = FirstCrowdVariant(roster);
            var body = Spawn(roster, anims, player.transform.position, player.transform.rotation);
            if (body == null) return;
            player.gameObject.SetActive(false);
            Possess(body);
        }

        static int FirstCrowdVariant(ZombieRoster roster)
        {
            for (int i = 0; i < roster.variants.Count; i++) if (roster.variants[i].weight > 0f && !roster.variants[i].boss) return i;
            return 0;
        }

        static ZombieBody Spawn(ZombieRoster roster, ZombieAnimSet anims, Vector3 feet, Quaternion rot)
        {
            int n = roster.variants.Count;
            variantIndex = ((variantIndex % n) + n) % n;
            return ZombieFactory.Create(roster.variants[variantIndex], anims, styleIndex, feet, rot);
        }

        static void Possess(ZombieBody body)
        {
            brain = body.gameObject.AddComponent<ZombieKeyboardBrain>();
            body.autoGetUpSeconds = 0f;
            var cam = survivor != null ? survivor.ShoulderCam : null;
            if (cam != null) { cam.target = body.transform; cam.Aiming = false; }
            brain.cam = cam;
        }

        /// <summary>Swaps the zombie you're playing for another model (<paramref name="dVariant"/>) or style.</summary>
        public static void Cycle(int dVariant, int dStyle)
        {
            if (!Active) return;
            var roster = ZombieRoster.Load();
            var anims = ZombieAnimSet.Load();
            var old = brain.GetComponent<ZombieBody>();
            variantIndex += dVariant;
            styleIndex = anims.styles.Length > 0 ? ((styleIndex + dStyle) % anims.styles.Length + anims.styles.Length) % anims.styles.Length : 0;
            var body = Spawn(roster, anims, old.transform.position, old.transform.rotation);
            Object.Destroy(old.gameObject);
            if (body != null) Possess(body);
        }

        public static void Exit()
        {
            if (brain != null)
            {
                var body = brain.GetComponent<ZombieBody>();
                Object.Destroy(brain);
                brain = null;
                if (body != null) { body.autoGetUpSeconds = 3f; body.Move(default); }
            }
            if (survivor != null)
            {
                survivor.gameObject.SetActive(true);
                if (survivor.ShoulderCam != null)
                {
                    survivor.ShoulderCam.target = survivor.transform;
                    survivor.ShoulderCam.Crouched = false;
                    survivor.ShoulderCam.SnapBehind();
                }
            }
        }

        public static string CurrentName()
        {
            var roster = ZombieRoster.Load();
            var anims = ZombieAnimSet.Load();
            string v = roster != null && variantIndex >= 0 && variantIndex < roster.variants.Count ? roster.variants[variantIndex].id : "?";
            string s = anims != null && styleIndex < anims.styles.Length ? anims.styles[styleIndex].name : "?";
            return $"{v}  (model {variantIndex + 1}/{roster?.variants.Count ?? 0}), style {s}";
        }
    }
}
