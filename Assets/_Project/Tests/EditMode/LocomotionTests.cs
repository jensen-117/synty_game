using NUnit.Framework;
using SyntyGame.Player;
using UnityEngine;

namespace SyntyGame.Tests
{
    public class LocomotionTests
    {
        static readonly LocomotionTuning T = new LocomotionTuning();

        [Test]
        public void NoInput_IsIdle_OrCrouchIdle()
        {
            Assert.AreEqual(Gait.Idle, Locomotion.ChooseGait(Vector2.zero, false, false, false, true));
            Assert.AreEqual(Gait.Crouch, Locomotion.ChooseGait(Vector2.zero, true, false, false, false));
            Assert.AreEqual(0f, Locomotion.Speed(Gait.Idle, T));
        }

        [Test]
        public void DefaultMovement_Runs_AndShiftForwardSprints()
        {
            Assert.AreEqual(Gait.Run, Locomotion.ChooseGait(new Vector2(0, 1), false, false, false, false));
            Assert.AreEqual(Gait.Sprint, Locomotion.ChooseGait(new Vector2(0, 1), false, false, false, true));
        }

        [Test]
        public void WalkMode_Walks_AndShiftStillSprints()
        {
            Assert.AreEqual(Gait.Walk, Locomotion.ChooseGait(new Vector2(0, 1), false, false, true, false));
            Assert.AreEqual(Gait.Sprint, Locomotion.ChooseGait(new Vector2(0, 1), false, false, true, true));
            Assert.AreEqual(Gait.Walk, Locomotion.ChooseGait(new Vector2(0, -1), false, false, true, true));
        }

        [Test]
        public void NoSprint_Backwards_Sideways_Aiming_OrCrouched()
        {
            Assert.AreEqual(Gait.Run, Locomotion.ChooseGait(new Vector2(0, -1), false, false, false, true));
            Assert.AreEqual(Gait.Run, Locomotion.ChooseGait(new Vector2(1, 0), false, false, false, true));
            Assert.AreEqual(Gait.Walk, Locomotion.ChooseGait(new Vector2(0, 1), false, true, false, true));
            Assert.AreEqual(Gait.Crouch, Locomotion.ChooseGait(new Vector2(0, 1), true, false, false, true));
        }

        [Test]
        public void Speeds_And_Noise_RiseWithGait()
        {
            Assert.Less(Locomotion.Speed(Gait.Crouch, T), Locomotion.Speed(Gait.Run, T));
            Assert.Less(Locomotion.Speed(Gait.Walk, T), Locomotion.Speed(Gait.Run, T));
            Assert.Less(Locomotion.Speed(Gait.Run, T), Locomotion.Speed(Gait.Sprint, T));
            Assert.Less(Locomotion.NoiseRadius(Gait.Crouch, T), Locomotion.NoiseRadius(Gait.Walk, T));
            Assert.Less(Locomotion.NoiseRadius(Gait.Run, T), Locomotion.NoiseRadius(Gait.Sprint, T));
        }

        [Test]
        public void Movement_IsRelativeToCameraYaw()
        {
            var fwdAt90 = Locomotion.CameraRelative(new Vector2(0, 1), 90f);
            Assert.AreEqual(1f, fwdAt90.x, 1e-4f);
            Assert.AreEqual(0f, fwdAt90.z, 1e-4f);
            var diag = Locomotion.CameraRelative(new Vector2(1, 1), 0f);
            Assert.LessOrEqual(diag.magnitude, 1.0001f);
        }

        [Test]
        public void BlendCoordinates_AreInTheBodysFrame_AndScaled()
        {
            // Body faces +X; moving +X is "forward".
            var b = Locomotion.BlendCoordinates(new Vector3(3, 0, 0), Quaternion.Euler(0, 90, 0), 1.5f);
            Assert.AreEqual(0f, b.x, 1e-4f);
            Assert.AreEqual(2f, b.y, 1e-4f);
            // Moving +Z while facing +X is a strafe to the left.
            var s = Locomotion.BlendCoordinates(new Vector3(0, 0, 2), Quaternion.Euler(0, 90, 0), 1f);
            Assert.AreEqual(-2f, s.x, 1e-4f);
        }

        [Test]
        public void AlongPath_HitsEndsAndMidpoint()
        {
            var path = new[] { Vector3.zero, new Vector3(0, 1, 0), new Vector3(0, 1, 1) };
            Assert.AreEqual(Vector3.zero, CharacterMotor.AlongPath(path, 0f));
            Assert.AreEqual(new Vector3(0, 1, 1), CharacterMotor.AlongPath(path, 1f));
            Assert.That(Vector3.Distance(new Vector3(0, 1, 0), CharacterMotor.AlongPath(path, 0.5f)), Is.LessThan(1e-4f));
        }
    }
}
