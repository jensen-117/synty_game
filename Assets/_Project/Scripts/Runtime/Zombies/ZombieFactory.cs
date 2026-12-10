using SyntyGame.Player;
using UnityEngine;

namespace SyntyGame.Zombies
{
    /// <summary>
    /// Puts a working zombie together at runtime from a roster model and an animation style: a CharacterMotor body
    /// tuned to the style's recorded speeds (so feet don't slide), a <see cref="ZombieBody"/>, and the model with
    /// the style's Animator controller and a <see cref="ZombieAnimator"/>. No brain: add one.
    /// </summary>
    public static class ZombieFactory
    {
        public static ZombieBody Create(ZombieRoster.Variant variant, ZombieAnimSet anims, int style, Vector3 feet, Quaternion rotation)
        {
            if (variant == null || variant.prefab == null || anims == null || anims.styles.Length == 0) return null;
            style = ((style % anims.styles.Length) + anims.styles.Length) % anims.styles.Length;
            var s = anims.styles[style];

            var root = new GameObject($"Zombie_{variant.id}");
            root.SetActive(false); // configure everything before Awake runs
            root.transform.SetPositionAndRotation(feet, rotation);
            root.AddComponent<CharacterController>();
            var motor = root.AddComponent<CharacterMotor>();
            motor.planks = 0;
            var t = motor.tuning;
            t.walkSpeed = s.shambleSpeed;
            t.runSpeed = s.chaseSpeed;
            t.sprintSpeed = s.sprintSpeed;
            t.crouchSpeed = s.crawlSpeed;
            t.acceleration = 6f;
            t.turnSpeed = 220f;
            // Zombie footsteps make no noise events: zombies listen for people, not each other's feet.
            t.crouchNoise = t.walkNoise = t.runNoise = t.sprintNoise = 0f;

            var body = root.AddComponent<ZombieBody>();
            body.anims = anims;
            body.style = style;

            var model = Object.Instantiate(variant.prefab, root.transform);
            model.name = variant.prefab.name;
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            foreach (var c in model.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            var animator = model.GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.runtimeAnimatorController = s.controller;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.gameObject.AddComponent<ZombieAnimator>();
            }
            else Debug.LogWarning($"[Zombies] {variant.id} has no Animator");

            root.SetActive(true);
            // Recorded speeds are for a body of human scale 1: scale them to this model so its feet don't slide.
            if (animator != null && animator.isHuman && animator.humanScale > 0.1f)
            {
                float hs = animator.humanScale;
                t.walkSpeed *= hs; t.runSpeed *= hs; t.sprintSpeed *= hs; t.crouchSpeed *= hs;
            }
            return body;
        }
    }
}
