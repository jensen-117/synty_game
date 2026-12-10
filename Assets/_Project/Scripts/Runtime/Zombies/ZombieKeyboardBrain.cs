using SyntyGame.Player;
using SyntyGame.World;
using UnityEngine;

namespace SyntyGame.Zombies
{
    /// <summary>
    /// Your hands on a zombie body (Play as Zombie). Movement like the survivor; the mouse and number keys fire
    /// every action and every reaction so each clip can be checked and tuned by hand. Added by <see cref="ZombiePlay"/>.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(ZombieBody))]
    public class ZombieKeyboardBrain : MonoBehaviour
    {
        public ShoulderCamera cam;
        [Tooltip("Default pace when not sprinting: chase (true) or shamble. V toggles it.")]
        public bool chaseByDefault;

        ZombieBody body;
        string last = "";

        void Awake() => body = GetComponent<ZombieBody>();

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F2)) { ZombiePlay.Exit(); return; }
            if (Input.GetKeyDown(KeyCode.RightBracket)) { ZombiePlay.Cycle(1, 0); return; }
            if (Input.GetKeyDown(KeyCode.LeftBracket)) { ZombiePlay.Cycle(-1, 0); return; }
            if (Input.GetKeyDown(KeyCode.Period)) { ZombiePlay.Cycle(0, 1); return; }
            if (Input.GetKeyDown(KeyCode.Comma)) { ZombiePlay.Cycle(0, -1); return; }
            if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; return; }
            if (Input.GetKeyDown(KeyCode.Escape)) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            bool locked = Cursor.lockState == CursorLockMode.Locked;

            var input = new Vector2(
                (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
                (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
            input = Vector2.ClampMagnitude(input, 1f);
            if (Input.GetKeyDown(KeyCode.V)) chaseByDefault = !chaseByDefault;
            bool sprint = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            // What it does
            if (locked && Input.GetMouseButtonDown(0)) Did("swipe", body.Attack());
            if (locked && Input.GetMouseButtonDown(1)) Did("bite", body.Bite());
            if (Input.GetKeyDown(KeyCode.F)) Did("scream", body.Scream());
            if (Input.GetKeyDown(KeyCode.C)) Did(body.Crawling ? "stand up" : "crawl", body.SetCrawl(!body.Crawling));
            if (Input.GetKeyDown(KeyCode.E))
            {
                var w = WindowAhead();
                if (w == null) Did("no window in reach", false);
                else if (w.logic.Passable) Did("climb through", body.ClimbThrough(w));
                else Did("bash window", body.Attack());
            }

            // What's done to it (testing)
            var p = transform.position;
            if (Input.GetKeyDown(KeyCode.Alpha1)) Hit("hit from the front", 10, p + transform.forward * 2f);
            if (Input.GetKeyDown(KeyCode.Alpha2)) Hit("hit from behind", 10, p - transform.forward * 2f);
            if (Input.GetKeyDown(KeyCode.Alpha3)) Hit("hit from the left", 10, p - transform.right * 2f);
            if (Input.GetKeyDown(KeyCode.Alpha4)) Hit("hit from the right", 10, p + transform.right * 2f);
            if (Input.GetKeyDown(KeyCode.Alpha5)) Hit("heavy hit from the front", body.knockbackDamage, p + transform.forward * 2f);
            if (Input.GetKeyDown(KeyCode.G)) { body.KnockDown(true); last = "knocked down from the front"; }
            if (Input.GetKeyDown(KeyCode.H)) { body.KnockDown(false); last = "knocked down from behind"; }
            if (Input.GetKeyDown(KeyCode.Space)) Did("get up", body.GetUp());
            if (Input.GetKeyDown(KeyCode.K))
            {
                if (body.Dead) { body.Revive(); last = "revived"; }
                else { body.Die(p + transform.forward * 2f); last = "killed from the front"; }
            }
            if (Input.GetKeyDown(KeyCode.J) && !body.Dead) { body.Die(p - transform.forward * 2f); last = "killed from behind"; }

            float yaw = cam != null ? cam.Yaw : transform.eulerAngles.y;
            body.Move(new MotorCommand
            {
                move = Locomotion.CameraRelative(input, yaw),
                walk = !chaseByDefault,
                sprint = sprint,
            });
            if (cam != null)
            {
                cam.Aiming = false;
                cam.Crouched = body.Crawling || body.Down || body.Dead;
            }
        }

        void Did(string what, bool ok) => last = ok ? what : $"{what} (can't now)";

        void Hit(string what, int damage, Vector3 from)
        {
            body.TakeHit(damage, from);
            last = $"{what} ({damage} damage)";
        }

        ModularWindow WindowAhead()
        {
            var chest = transform.position + Vector3.up * 1.2f;
            ModularWindow best = null;
            float bestD = 1.6f;
            foreach (var col in Physics.OverlapSphere(chest + transform.forward * 0.7f, 0.9f, ~0, QueryTriggerInteraction.Collide))
            {
                var w = col.GetComponentInParent<ModularWindow>();
                if (w == null) continue;
                float d = Vector3.Distance(chest, w.Centre);
                if (d < bestD) { bestD = d; best = w; }
            }
            return best;
        }

        void OnGUI()
        {
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            GUI.Label(new Rect(10, 10, 1400, 22), locked
                ? "ZOMBIE  WASD move, V shamble/chase, Shift sprint, C crawl, LMB swipe, RMB bite, F scream, E window (bash/climb), F2 back to survivor, Esc release mouse"
                : "ZOMBIE  Click to play");
            GUI.Label(new Rect(10, 30, 1400, 22), "Test: 1-4 hit from front/back/left/right, 5 heavy hit, G/H knock down front/back, Space get up, K kill/revive, J kill from behind, [ ] model, , . style");
            var m = body.Motor;
            string state = body.Dead ? "DEAD" : body.Down ? "DOWN" : body.Crawling ? "crawling" : m.Gait.ToString();
            GUI.Label(new Rect(10, 50, 1400, 22), $"{ZombiePlay.CurrentName()}   HP {body.Health}/{body.maxHealth}   {state}   {(chaseByDefault ? "chase" : "shamble")} pace   {body.Current}   last: {last}");
        }
    }
}
