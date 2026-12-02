using System;
using UnityEngine;

namespace DuskPatrol
{
    /// <summary>Terrain query used by the flight model so the aircraft can hug the ground safely.</summary>
    public interface IHeightField
    {
        float HeightAt(Vector3 position);
    }

    public struct FlightInput
    {
        public float StickX;
        public float StickY;
        public bool HasInput;
        public bool Boost;
    }

    public struct FlightBasis
    {
        public Vector3 Right;
        public Vector3 Up;
        public Vector3 Forward;
    }

    /// <summary>
    /// Arcade flight state machine. Pure data + math: no Unity components, no per-frame allocations.
    /// Positions are "virtual world" coordinates; rendering is done by moving a parent root by
    /// -Position so the sky shader can ray-march the terrain from the player's virtual position.
    /// </summary>
    public sealed class FlightModel
    {
        public const float CruiseSpeed = 168.0f;
        public const float BoostSpeed = 430.0f;
        public const float MinSpeed = 120.0f;
        public const float MaxAltitude = 1300.0f;
        public const float CeilingSoft = 1080.0f;

        private static readonly float[] LookAheadTimes = { 0.45f, 1.0f, 1.9f, 3.1f };

        private Vector3 position = new Vector3(900.0f, 430.0f, 1500.0f);
        private float yaw = -2.2f;
        private float pitch;
        private float roll;
        private float omega;
        private float speed = CruiseSpeed;
        private float boost;
        private float fuel = 1.0f;
        private float spinTime = -1.0f;
        private float spin;
        private float spinDirection = 1.0f;
        private float flipTime = 1.0f;
        private float flipFrom;
        private float flipTo;
        private float flipCurrent;
        private float altitudeAgl = 430.0f;
        private float distanceTravelled;
        private float verticalSpeed;

        public IHeightField Terrain { get; set; }

        public Vector3 Position => position;
        public float Yaw => yaw;
        public float Pitch => pitch;
        public float Roll => roll;
        public float Speed => speed;
        public float Speed01 => Mathf.Clamp01((speed - MinSpeed) / (BoostSpeed - MinSpeed));
        public float BoostLevel => boost;
        public float Fuel => fuel;
        public float Spin => spin;
        public float AltitudeAgl => altitudeAgl;
        public float DistanceTravelled => distanceTravelled;
        public float VerticalSpeed => verticalSpeed;
        public float HeadingDegrees => (yaw * Mathf.Rad2Deg + 360.0f) % 360.0f;
        public bool HitFloor { get; private set; }
        public bool Inverted => flipTo > 0.5f;
        public float RollLimit { get; set; } = 0.75f;

        public void Reset()
        {
            position = new Vector3(900.0f, 430.0f, 1500.0f);
            yaw = -2.2f;
            pitch = 0.0f;
            roll = 0.0f;
            omega = 0.0f;
            speed = CruiseSpeed;
            boost = 0.0f;
            fuel = 1.0f;
            altitudeAgl = 430.0f;
            distanceTravelled = 0.0f;
            verticalSpeed = 0.0f;
            HitFloor = false;
            spinTime = -1.0f;
            spin = 0.0f;
            flipTime = 1.0f;
            flipFrom = 0.0f;
            flipTo = 0.0f;
            flipCurrent = 0.0f;
        }

        public void TriggerRoll()
        {
            if (spinTime >= 0.0f)
                return;
            spinTime = 0.0f;
            spinDirection = omega >= 0.0f ? 1.0f : -1.0f;
        }

        public void ToggleInverted()
        {
            if (flipTime < 1.0f)
                return;
            flipFrom = flipCurrent;
            flipTo = flipTo > 0.5f ? 0.0f : Mathf.PI;
            flipTime = 0.0f;
        }

        public float GetTotalRoll()
        {
            return roll + spin + flipCurrent;
        }

        public FlightBasis GetBasis()
        {
            float cosPitch = Mathf.Cos(pitch);
            var forward = new Vector3(
                Mathf.Sin(yaw) * cosPitch,
                Mathf.Sin(pitch),
                -Mathf.Cos(yaw) * cosPitch);
            var rightLevel = new Vector3(Mathf.Cos(yaw), 0.0f, Mathf.Sin(yaw));
            var upLevel = Vector3.Cross(rightLevel, forward);
            float totalRoll = GetTotalRoll();
            float c = Mathf.Cos(totalRoll);
            float s = Mathf.Sin(totalRoll);
            return new FlightBasis
            {
                Right = rightLevel * c - upLevel * s,
                Up = upLevel * c + rightLevel * s,
                Forward = forward
            };
        }

        public void Update(float deltaTime, FlightInput input, float groundHeight)
        {
            if (deltaTime <= 0.0f)
                return;

            float targetYawRate;
            float targetPitch;
            float targetRoll;
            if (input.HasInput)
            {
                float stickX = DeadZone(input.StickX);
                float stickY = DeadZone(input.StickY);
                targetYawRate = stickX * 0.78f;
                targetPitch = stickY * 1.15f;
                targetRoll = stickX * RollLimit;
            }
            else
            {
                targetYawRate = 0.0f;
                targetPitch = 0.0f;
                targetRoll = 0.0f;
            }

            float cosPitch = Mathf.Cos(pitch);
            var forward = new Vector3(
                Mathf.Sin(yaw) * cosPitch,
                Mathf.Sin(pitch),
                -Mathf.Cos(yaw) * cosPitch);

            // Terrain avoidance: sample a few points along the velocity vector and pitch up as needed.
            if (Terrain != null)
            {
                for (int i = 0; i < LookAheadTimes.Length; i++)
                {
                    float time = LookAheadTimes[i];
                    Vector3 probe = position + forward * speed * time;
                    float ground = Mathf.Max(Terrain.HeightAt(probe), 0.0f);
                    if (ground <= 0.5f && time > 0.6f)
                        continue;
                    float clearance = probe.y - ground;
                    float required = clearance >= 26.0f ? 0.0f : 1.0f;
                    if (required <= 0.0f)
                        continue;
                    float requiredPitch = Mathf.Atan2(ground + 26.0f - position.y, Mathf.Max(speed * time, 1.0f));
                    if (requiredPitch > targetPitch)
                        targetPitch = Mathf.Min(requiredPitch, 0.85f);
                }
            }
            else
            {
                float requiredPitch = Mathf.Atan2(Mathf.Max(groundHeight, 0.0f) + 26.0f - position.y, Mathf.Max(speed * 1.1f, 1.0f));
                if (requiredPitch > targetPitch)
                    targetPitch = Mathf.Min(requiredPitch, 0.85f);
            }

            if (position.y > CeilingSoft)
                targetPitch = Mathf.Min(targetPitch, (MaxAltitude - position.y) * 0.006f);

            float previousY = position.y;

            omega += (targetYawRate - omega) * Damp(deltaTime, 5.6f);
            yaw = WrapPi(yaw + omega * deltaTime);
            roll += (targetRoll - roll) * Damp(deltaTime, 5.5f);
            pitch += (targetPitch - pitch) * Damp(deltaTime, 5.0f);

            if (flipTime < 1.0f)
            {
                flipTime = Mathf.Min(1.0f, flipTime + deltaTime / 0.7f);
                float t = flipTime * flipTime * (3.0f - 2.0f * flipTime);
                flipCurrent = Mathf.Lerp(flipFrom, flipTo, t);
            }

            bool wantsBoost = input.Boost && fuel > 0.0f;
            fuel = wantsBoost
                ? Mathf.Max(0.0f, fuel - deltaTime / 14.0f)
                : Mathf.Min(1.0f, fuel + deltaTime / 3.5f);
            boost += ((wantsBoost ? 1.0f : 0.0f) - boost) * Damp(deltaTime, wantsBoost ? 6.5f : 3.0f);

            if (spinTime >= 0.0f)
            {
                spinTime += deltaTime / 0.9f;
                if (spinTime >= 1.0f)
                {
                    spinTime = -1.0f;
                    spin = 0.0f;
                }
                else
                {
                    float t = spinTime * spinTime * (3.0f - 2.0f * spinTime);
                    spin = spinDirection * Mathf.PI * 2.0f * t;
                }
            }

            float targetSpeed = Mathf.Lerp(CruiseSpeed, BoostSpeed, boost) - Mathf.Sin(pitch) * 50.0f;
            speed = Mathf.Clamp(Mathf.Lerp(speed, targetSpeed, Damp(deltaTime, 3.0f)), MinSpeed, BoostSpeed);

            Vector3 step = GetBasis().Forward * speed * deltaTime;
            position += step;
            distanceTravelled += step.magnitude;

            if (position.y > MaxAltitude)
                position = new Vector3(position.x, MaxAltitude, position.z);

            bool overWater = groundHeight < 0.5f;
            float baseHeight = overWater ? Mathf.Max(groundHeight, 0.0f) : groundHeight;
            float floorHeight = baseHeight + (overWater ? 9.5f : 13.0f);
            if (position.y < floorHeight)
            {
                position.y = floorHeight;
                HitFloor = true;
                if (pitch < 0.02f)
                    pitch += (0.02f - pitch) * Damp(deltaTime, 6.0f);
                speed = Mathf.Max(MinSpeed, speed - deltaTime * 120.0f);
            }
            else
            {
                HitFloor = false;
            }
            altitudeAgl = position.y - baseHeight;
            verticalSpeed = (position.y - previousY) / deltaTime;
        }

        private static float Damp(float deltaTime, float rate)
        {
            return 1.0f - Mathf.Exp(-rate * deltaTime);
        }

        private static float DeadZone(float value)
        {
            float magnitude = Mathf.Abs(value);
            float curved = Mathf.Pow(Mathf.Clamp01((magnitude - 0.04f) / 0.96f), 1.25f);
            return value < 0.0f ? -curved : curved;
        }

        private static float WrapPi(float angle)
        {
            while (angle > Mathf.PI)
                angle -= Mathf.PI * 2.0f;
            while (angle < -Mathf.PI)
                angle += Mathf.PI * 2.0f;
            return angle;
        }
    }
}
