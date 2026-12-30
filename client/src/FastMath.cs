using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using UV3 = UnityEngine.Vector3;
using UV2 = UnityEngine.Vector2;
using UV4 = UnityEngine.Vector4;
using UQ = UnityEngine.Quaternion;
using UM = UnityEngine.Matrix4x4;
using UC = UnityEngine.Color;

namespace Atsuko.FastMath
{
    public static class Mathf
    {
        public const float PI = (float)Math.PI;
        public const float Infinity = float.PositiveInfinity;
        public const float NegativeInfinity = float.NegativeInfinity;
        public const float Deg2Rad = PI * 2f / 360f;
        public const float Rad2Deg = 1f / Deg2Rad;
        public static readonly float Epsilon = float.Epsilon;

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Sin(float f) => MathF.Sin(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Cos(float f) => MathF.Cos(f);
        public static float Tan(float f) => MathF.Tan(f);
        public static float Asin(float f) => MathF.Asin(f);
        public static float Acos(float f) => MathF.Acos(f);
        public static float Atan(float f) => MathF.Atan(f);
        public static float Atan2(float y, float x) => MathF.Atan2(y, x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Sqrt(float f) => MathF.Sqrt(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Abs(float f) => Math.Abs(f);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int Abs(int v) => Math.Abs(v);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Min(float a, float b) => a < b ? a : b;
        public static float Min(params float[] values) { if (values.Length == 0) return 0; float m = values[0]; for (int i = 1; i < values.Length; i++) if (values[i] < m) m = values[i]; return m; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int Min(int a, int b) => a < b ? a : b;
        public static int Min(params int[] values) { if (values.Length == 0) return 0; int m = values[0]; for (int i = 1; i < values.Length; i++) if (values[i] < m) m = values[i]; return m; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Max(float a, float b) => a > b ? a : b;
        public static float Max(params float[] values) { if (values.Length == 0) return 0; float m = values[0]; for (int i = 1; i < values.Length; i++) if (values[i] > m) m = values[i]; return m; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int Max(int a, int b) => a > b ? a : b;
        public static int Max(params int[] values) { if (values.Length == 0) return 0; int m = values[0]; for (int i = 1; i < values.Length; i++) if (values[i] > m) m = values[i]; return m; }
        public static float Pow(float f, float p) => MathF.Pow(f, p);
        public static float Exp(float power) => MathF.Exp(power);
        public static float Log(float f, float p) => MathF.Log(f, p);
        public static float Log(float f) => MathF.Log(f);
        public static float Log10(float f) => MathF.Log10(f);
        public static float Ceil(float f) => MathF.Ceiling(f);
        public static float Floor(float f) => MathF.Floor(f);
        public static float Round(float f) => MathF.Round(f);
        public static int CeilToInt(float f) => (int)MathF.Ceiling(f);
        public static int FloorToInt(float f) => (int)MathF.Floor(f);
        public static int RoundToInt(float f) => (int)MathF.Round(f);
        public static float Sign(float f) => f >= 0f ? 1f : -1f;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float LerpUnclamped(float a, float b, float t) => a + (b - a) * t;
        public static float LerpAngle(float a, float b, float t) { float d = Repeat(b - a, 360); if (d > 180) d -= 360; return a + d * Clamp01(t); }
        public static float MoveTowards(float current, float target, float maxDelta) => Abs(target - current) <= maxDelta ? target : current + Sign(target - current) * maxDelta;
        public static float SmoothStep(float from, float to, float t) { t = Clamp01(t); t = -2.0F * t * t * t + 3.0F * t * t; return to * t + from * (1F - t); }
        public static bool Approximately(float a, float b) => Abs(b - a) < Max(0.000001f * Max(Abs(a), Abs(b)), Epsilon * 8);
        public static float Repeat(float t, float length) => Clamp(t - Floor(t / length) * length, 0.0f, length);
        public static float PingPong(float t, float length) { t = Repeat(t, length * 2F); return length - Abs(t - length); }
        public static float InverseLerp(float a, float b, float value) => a != b ? Clamp01((value - a) / (b - a)) : 0.0f;
        public static float DeltaAngle(float current, float target) { float delta = Repeat(target - current, 360.0F); if (delta > 180.0F) delta -= 360.0F; return delta; }
        public static bool IsPowerOfTwo(int value) => (value & (value - 1)) == 0;
        public static int NextPowerOfTwo(int value) { value -= 1; value |= value >> 16; value |= value >> 8; value |= value >> 4; value |= value >> 2; value |= value >> 1; return value + 1; }
        public static float SmoothDamp(float current, float target, ref float currentVelocity, float smoothTime, float maxSpeed, float deltaTime)
        {
            smoothTime = Max(0.0001F, smoothTime); float omega = 2F / smoothTime; float x = omega * deltaTime;
            float exp = 1F / (1F + x + 0.48F * x * x + 0.235F * x * x * x); float change = current - target; float originalTo = target;
            float maxChange = maxSpeed * smoothTime; change = Clamp(change, -maxChange, maxChange); target = current - change;
            float temp = (currentVelocity + omega * change) * deltaTime; currentVelocity = (currentVelocity - omega * temp) * exp;
            float output = target + (change + temp) * exp;
            if (originalTo - current > 0.0F == output > originalTo) { output = originalTo; currentVelocity = (output - originalTo) / deltaTime; }
            return output;
        }
        public static float SmoothDamp(float current, float target, ref float currentVelocity, float smoothTime) => SmoothDamp(current, target, ref currentVelocity, smoothTime, Infinity, UnityEngine.Time.deltaTime);
        public static float PerlinNoise(float x, float y) => UnityEngine.Mathf.PerlinNoise(x, y);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BoneWeight : IEquatable<BoneWeight>
    {
        public float weight0, weight1, weight2, weight3;
        public int boneIndex0, boneIndex1, boneIndex2, boneIndex3;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static implicit operator UnityEngine.BoneWeight(BoneWeight v) => Unsafe.As<BoneWeight, UnityEngine.BoneWeight>(ref v);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static implicit operator BoneWeight(UnityEngine.BoneWeight v) => Unsafe.As<UnityEngine.BoneWeight, BoneWeight>(ref v);
        public bool Equals(BoneWeight o) => weight0 == o.weight0 && weight1 == o.weight1 && weight2 == o.weight2 && weight3 == o.weight3 && boneIndex0 == o.boneIndex0 && boneIndex1 == o.boneIndex1 && boneIndex2 == o.boneIndex2 && boneIndex3 == o.boneIndex3;
        public override bool Equals(object o) => o is BoneWeight b && Equals(b);
        public override int GetHashCode() => HashCode.Combine(weight0, weight1, boneIndex0, boneIndex1, boneIndex2, boneIndex3);
        public static bool operator ==(BoneWeight a, BoneWeight b) => a.Equals(b);
        public static bool operator !=(BoneWeight a, BoneWeight b) => !a.Equals(b);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Vector3 : IEquatable<Vector3>
    {
        public const float kEpsilon = 0.00001F;
        public const float kEpsilonNormalSqrt = 1e-15F;
        public float x, y, z;

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public Vector3(float x, float y) { this.x = x; this.y = y; z = 0F; }

        public float this[int index]
        {
            get => index switch { 0 => x, 1 => y, 2 => z, _ => throw new IndexOutOfRangeException("Invalid Vector3 index!") };
            set { switch (index) { case 0: x = value; break; case 1: y = value; break; case 2: z = value; break; default: throw new IndexOutOfRangeException("Invalid Vector3 index!"); } }
        }
        public void Set(float newX, float newY, float newZ) { x = newX; y = newY; z = newZ; }

        public static Vector3 zero => new Vector3(0F, 0F, 0F);
        public static Vector3 one => new Vector3(1F, 1F, 1F);
        public static Vector3 up => new Vector3(0F, 1F, 0F);
        public static Vector3 down => new Vector3(0F, -1F, 0F);
        public static Vector3 left => new Vector3(-1F, 0F, 0F);
        public static Vector3 right => new Vector3(1F, 0F, 0F);
        public static Vector3 forward => new Vector3(0F, 0F, 1F);
        public static Vector3 back => new Vector3(0F, 0F, -1F);
        public static Vector3 positiveInfinity => new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        public static Vector3 negativeInfinity => new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

        public float magnitude { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => MathF.Sqrt(x * x + y * y + z * z); }
        public float sqrMagnitude { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => x * x + y * y + z * z; }
        public Vector3 normalized { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Normalize(this); }
        public void Normalize() { float mag = magnitude; if (mag > kEpsilon) { x /= mag; y /= mag; z /= mag; } else { x = y = z = 0; } }

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector3 Normalize(Vector3 value) { float mag = MathF.Sqrt(value.x * value.x + value.y * value.y + value.z * value.z); return mag > kEpsilon ? new Vector3(value.x / mag, value.y / mag, value.z / mag) : zero; }
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static float Distance(Vector3 a, Vector3 b) { float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z; return MathF.Sqrt(dx * dx + dy * dy + dz * dz); }
        public static float Magnitude(Vector3 v) => v.magnitude;
        public static float SqrMagnitude(Vector3 v) => v.sqrMagnitude;
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) { t = Mathf.Clamp01(t); return new Vector3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t); }
        public static Vector3 LerpUnclamped(Vector3 a, Vector3 b, float t) => new Vector3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
        public static Vector3 MoveTowards(Vector3 current, Vector3 target, float maxDistanceDelta)
        {
            float tx = target.x - current.x, ty = target.y - current.y, tz = target.z - current.z; float sq = tx * tx + ty * ty + tz * tz;
            if (sq == 0 || (maxDistanceDelta >= 0 && sq <= maxDistanceDelta * maxDistanceDelta)) return target;
            float dist = MathF.Sqrt(sq); return new Vector3(current.x + tx / dist * maxDistanceDelta, current.y + ty / dist * maxDistanceDelta, current.z + tz / dist * maxDistanceDelta);
        }
        public static Vector3 Scale(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
        public void Scale(Vector3 scale) { x *= scale.x; y *= scale.y; z *= scale.z; }
        public static Vector3 Reflect(Vector3 inDirection, Vector3 inNormal) { float f = -2F * Dot(inNormal, inDirection); return new Vector3(f * inNormal.x + inDirection.x, f * inNormal.y + inDirection.y, f * inNormal.z + inDirection.z); }
        public static Vector3 Project(Vector3 vector, Vector3 onNormal)
        {
            float sqrMag = Dot(onNormal, onNormal); if (sqrMag < Mathf.Epsilon) return zero;
            float dot = Dot(vector, onNormal); return new Vector3(onNormal.x * dot / sqrMag, onNormal.y * dot / sqrMag, onNormal.z * dot / sqrMag);
        }
        public static Vector3 ProjectOnPlane(Vector3 vector, Vector3 planeNormal)
        {
            float sqrMag = Dot(planeNormal, planeNormal); if (sqrMag < Mathf.Epsilon) return vector;
            float dot = Dot(vector, planeNormal); return new Vector3(vector.x - planeNormal.x * dot / sqrMag, vector.y - planeNormal.y * dot / sqrMag, vector.z - planeNormal.z * dot / sqrMag);
        }
        public static float Angle(Vector3 from, Vector3 to)
        {
            float denominator = MathF.Sqrt(from.sqrMagnitude * to.sqrMagnitude); if (denominator < kEpsilonNormalSqrt) return 0F;
            float dot = Mathf.Clamp(Dot(from, to) / denominator, -1F, 1F); return MathF.Acos(dot) * Mathf.Rad2Deg;
        }
        public static float SignedAngle(Vector3 from, Vector3 to, Vector3 axis)
        {
            float unsignedAngle = Angle(from, to); float cx = from.y * to.z - from.z * to.y, cy = from.z * to.x - from.x * to.z, cz = from.x * to.y - from.y * to.x;
            float sign = MathF.Sign(axis.x * cx + axis.y * cy + axis.z * cz); return unsignedAngle * (sign == 0 ? 1 : sign);
        }
        public static Vector3 ClampMagnitude(Vector3 vector, float maxLength)
        {
            float sqrmag = vector.sqrMagnitude; if (sqrmag > maxLength * maxLength) { float mag = MathF.Sqrt(sqrmag); return new Vector3(vector.x / mag * maxLength, vector.y / mag * maxLength, vector.z / mag * maxLength); }
            return vector;
        }
        public static Vector3 Min(Vector3 a, Vector3 b) => new Vector3(MathF.Min(a.x, b.x), MathF.Min(a.y, b.y), MathF.Min(a.z, b.z));
        public static Vector3 Max(Vector3 a, Vector3 b) => new Vector3(MathF.Max(a.x, b.x), MathF.Max(a.y, b.y), MathF.Max(a.z, b.z));
        public static Vector3 Slerp(Vector3 a, Vector3 b, float t) => SlerpUnclamped(a, b, Mathf.Clamp01(t));
        public static Vector3 SlerpUnclamped(Vector3 a, Vector3 b, float t)
        {
            float la = a.magnitude, lb = b.magnitude;
            if (la < kEpsilon || lb < kEpsilon) return LerpUnclamped(a, b, t);
            Vector3 na = a / la, nb = b / lb; float dot = Mathf.Clamp(Dot(na, nb), -1f, 1f);
            float len = la + (lb - la) * t;
            if (dot > 0.9995f) return LerpUnclamped(na, nb, t).normalized * len;
            if (dot < -0.9995f)
            {
                Vector3 axis = Cross(na, right); if (axis.sqrMagnitude < 1e-6f) axis = Cross(na, up); axis = axis.normalized;
                return (Quaternion.AngleAxis(180f * t, axis) * na) * len;
            }
            float theta = MathF.Acos(dot) * t; Vector3 rel = (nb - na * dot).normalized;
            return (na * MathF.Cos(theta) + rel * MathF.Sin(theta)) * len;
        }
        public static Vector3 OrthoNormalizeDummy(Vector3 v) => v.normalized;

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector3 operator -(Vector3 a) => new Vector3(-a.x, -a.y, -a.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector3 operator *(Vector3 a, float d) => new Vector3(a.x * d, a.y * d, a.z * d);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector3 operator *(float d, Vector3 a) => new Vector3(a.x * d, a.y * d, a.z * d);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Vector3 operator /(Vector3 a, float d) => new Vector3(a.x / d, a.y / d, a.z / d);
        public static bool operator ==(Vector3 lhs, Vector3 rhs) { float dx = lhs.x - rhs.x, dy = lhs.y - rhs.y, dz = lhs.z - rhs.z; return dx * dx + dy * dy + dz * dz < kEpsilon * kEpsilon; }
        public static bool operator !=(Vector3 lhs, Vector3 rhs) => !(lhs == rhs);
        public static Vector3 operator *(UQ rotation, Vector3 point) => (Quaternion)rotation * point;
        public static Vector3 operator +(Vector3 a, UV3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator +(UV3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, UV3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator -(UV3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static bool operator ==(Vector3 a, UV3 b) => a == (Vector3)b;
        public static bool operator !=(Vector3 a, UV3 b) => !(a == (Vector3)b);
        public static bool operator ==(UV3 a, Vector3 b) => (Vector3)a == b;
        public static bool operator !=(UV3 a, Vector3 b) => !((Vector3)a == b);

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static implicit operator UV3(Vector3 v) => Unsafe.As<Vector3, UV3>(ref v);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static implicit operator Vector3(UV3 v) => Unsafe.As<UV3, Vector3>(ref v);
        public static implicit operator Vector2(Vector3 v) => new Vector2(v.x, v.y);
        public static implicit operator Vector3(Vector2 v) => new Vector3(v.x, v.y, 0);
        public static implicit operator Vector4(Vector3 v) => new Vector4(v.x, v.y, v.z, 0);
        public static implicit operator UV4(Vector3 v) => new UV4 { x = v.x, y = v.y, z = v.z, w = 0 };
        public static implicit operator UV2(Vector3 v) => new UV2 { x = v.x, y = v.y };
        public static implicit operator Vector3(UV4 v) => new Vector3(v.x, v.y, v.z);
        public static implicit operator Vector3(UV2 v) => new Vector3(v.x, v.y, 0);

        public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2) ^ (z.GetHashCode() >> 2);
        public override bool Equals(object other) => other is Vector3 v && Equals(v);
        public bool Equals(Vector3 other) => x == other.x && y == other.y && z == other.z;
        public override string ToString() => ToString(null);
        public string ToString(string format) { format ??= "F2"; var c = System.Globalization.CultureInfo.InvariantCulture.NumberFormat; return $"({x.ToString(format, c)}, {y.ToString(format, c)}, {z.ToString(format, c)})"; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Vector2 : IEquatable<Vector2>
    {
        public const float kEpsilon = 0.00001F;
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float this[int index]
        {
            get => index switch { 0 => x, 1 => y, _ => throw new IndexOutOfRangeException("Invalid Vector2 index!") };
            set { switch (index) { case 0: x = value; break; case 1: y = value; break; default: throw new IndexOutOfRangeException("Invalid Vector2 index!"); } }
        }
        public void Set(float newX, float newY) { x = newX; y = newY; }
        public static Vector2 zero => new Vector2(0F, 0F);
        public static Vector2 one => new Vector2(1F, 1F);
        public static Vector2 up => new Vector2(0F, 1F);
        public static Vector2 down => new Vector2(0F, -1F);
        public static Vector2 left => new Vector2(-1F, 0F);
        public static Vector2 right => new Vector2(1F, 0F);
        public float magnitude => MathF.Sqrt(x * x + y * y);
        public float sqrMagnitude => x * x + y * y;
        public Vector2 normalized { get { float m = magnitude; return m > kEpsilon ? new Vector2(x / m, y / m) : zero; } }
        public void Normalize() { float m = magnitude; if (m > kEpsilon) { x /= m; y /= m; } else { x = y = 0; } }
        public static float Dot(Vector2 a, Vector2 b) => a.x * b.x + a.y * b.y;
        public static float Distance(Vector2 a, Vector2 b) { float dx = a.x - b.x, dy = a.y - b.y; return MathF.Sqrt(dx * dx + dy * dy); }
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t) { t = Mathf.Clamp01(t); return new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t); }
        public static Vector2 LerpUnclamped(Vector2 a, Vector2 b, float t) => new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);
        public static Vector2 Scale(Vector2 a, Vector2 b) => new Vector2(a.x * b.x, a.y * b.y);
        public static Vector2 Min(Vector2 a, Vector2 b) => new Vector2(MathF.Min(a.x, b.x), MathF.Min(a.y, b.y));
        public static Vector2 Max(Vector2 a, Vector2 b) => new Vector2(MathF.Max(a.x, b.x), MathF.Max(a.y, b.y));
        public static Vector2 Perpendicular(Vector2 d) => new Vector2(-d.y, d.x);
        public static float Angle(Vector2 from, Vector2 to)
        {
            float den = MathF.Sqrt(from.sqrMagnitude * to.sqrMagnitude); if (den < 1e-15F) return 0F;
            return MathF.Acos(Mathf.Clamp(Dot(from, to) / den, -1F, 1F)) * Mathf.Rad2Deg;
        }
        public static float SignedAngle(Vector2 from, Vector2 to) => Angle(from, to) * MathF.Sign(from.x * to.y - from.y * to.x);
        public static Vector2 ClampMagnitude(Vector2 v, float max) { float sq = v.sqrMagnitude; if (sq > max * max) { float m = MathF.Sqrt(sq); return new Vector2(v.x / m * max, v.y / m * max); } return v; }
        public static Vector2 MoveTowards(Vector2 c, Vector2 t, float d) { float tx = t.x - c.x, ty = t.y - c.y, sq = tx * tx + ty * ty; if (sq == 0 || (d >= 0 && sq <= d * d)) return t; float dist = MathF.Sqrt(sq); return new Vector2(c.x + tx / dist * d, c.y + ty / dist * d); }
        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static Vector2 operator *(Vector2 a, Vector2 b) => new Vector2(a.x * b.x, a.y * b.y);
        public static Vector2 operator /(Vector2 a, Vector2 b) => new Vector2(a.x / b.x, a.y / b.y);
        public static Vector2 operator -(Vector2 a) => new Vector2(-a.x, -a.y);
        public static Vector2 operator *(Vector2 a, float d) => new Vector2(a.x * d, a.y * d);
        public static Vector2 operator *(float d, Vector2 a) => new Vector2(a.x * d, a.y * d);
        public static Vector2 operator /(Vector2 a, float d) => new Vector2(a.x / d, a.y / d);
        public static bool operator ==(Vector2 l, Vector2 r) { float dx = l.x - r.x, dy = l.y - r.y; return dx * dx + dy * dy < kEpsilon * kEpsilon; }
        public static bool operator !=(Vector2 l, Vector2 r) => !(l == r);
        public static Vector2 operator +(Vector2 a, UV2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator +(UV2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, UV2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static Vector2 operator -(UV2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static implicit operator UV2(Vector2 v) => Unsafe.As<Vector2, UV2>(ref v);
        public static implicit operator Vector2(UV2 v) => Unsafe.As<UV2, Vector2>(ref v);
        public static implicit operator Vector4(Vector2 v) => new Vector4(v.x, v.y, 0, 0);
        public static implicit operator UV4(Vector2 v) => new UV4 { x = v.x, y = v.y };
        public static implicit operator UV3(Vector2 v) => new UV3 { x = v.x, y = v.y };
        public static implicit operator Vector2(UV3 v) => new Vector2(v.x, v.y);
        public static implicit operator Vector2(UV4 v) => new Vector2(v.x, v.y);
        public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2);
        public override bool Equals(object other) => other is Vector2 v && Equals(v);
        public bool Equals(Vector2 o) => x == o.x && y == o.y;
        public override string ToString() => ToString(null);
        public string ToString(string format) { format ??= "F2"; var c = System.Globalization.CultureInfo.InvariantCulture.NumberFormat; return $"({x.ToString(format, c)}, {y.ToString(format, c)})"; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Vector4 : IEquatable<Vector4>
    {
        public const float kEpsilon = 0.00001F;
        public float x, y, z, w;
        public Vector4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public Vector4(float x, float y, float z) { this.x = x; this.y = y; this.z = z; w = 0F; }
        public Vector4(float x, float y) { this.x = x; this.y = y; z = 0F; w = 0F; }
        public float this[int index]
        {
            get => index switch { 0 => x, 1 => y, 2 => z, 3 => w, _ => throw new IndexOutOfRangeException("Invalid Vector4 index!") };
            set { switch (index) { case 0: x = value; break; case 1: y = value; break; case 2: z = value; break; case 3: w = value; break; default: throw new IndexOutOfRangeException("Invalid Vector4 index!"); } }
        }
        public void Set(float nx, float ny, float nz, float nw) { x = nx; y = ny; z = nz; w = nw; }
        public static Vector4 zero => new Vector4(0F, 0F, 0F, 0F);
        public static Vector4 one => new Vector4(1F, 1F, 1F, 1F);
        public float magnitude => MathF.Sqrt(x * x + y * y + z * z + w * w);
        public float sqrMagnitude => x * x + y * y + z * z + w * w;
        public Vector4 normalized { get { float m = magnitude; return m > kEpsilon ? this / m : zero; } }
        public static float Dot(Vector4 a, Vector4 b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
        public static Vector4 Lerp(Vector4 a, Vector4 b, float t) { t = Mathf.Clamp01(t); return new Vector4(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t, a.w + (b.w - a.w) * t); }
        public static Vector4 Scale(Vector4 a, Vector4 b) => new Vector4(a.x * b.x, a.y * b.y, a.z * b.z, a.w * b.w);
        public static Vector4 operator +(Vector4 a, Vector4 b) => new Vector4(a.x + b.x, a.y + b.y, a.z + b.z, a.w + b.w);
        public static Vector4 operator -(Vector4 a, Vector4 b) => new Vector4(a.x - b.x, a.y - b.y, a.z - b.z, a.w - b.w);
        public static Vector4 operator -(Vector4 a) => new Vector4(-a.x, -a.y, -a.z, -a.w);
        public static Vector4 operator *(Vector4 a, float d) => new Vector4(a.x * d, a.y * d, a.z * d, a.w * d);
        public static Vector4 operator *(float d, Vector4 a) => new Vector4(a.x * d, a.y * d, a.z * d, a.w * d);
        public static Vector4 operator /(Vector4 a, float d) => new Vector4(a.x / d, a.y / d, a.z / d, a.w / d);
        public static bool operator ==(Vector4 l, Vector4 r) => (l - r).sqrMagnitude < kEpsilon * kEpsilon;
        public static bool operator !=(Vector4 l, Vector4 r) => !(l == r);
        public static implicit operator UV4(Vector4 v) => Unsafe.As<Vector4, UV4>(ref v);
        public static implicit operator Vector4(UV4 v) => Unsafe.As<UV4, Vector4>(ref v);
        public static implicit operator Vector3(Vector4 v) => new Vector3(v.x, v.y, v.z);
        public static implicit operator Vector2(Vector4 v) => new Vector2(v.x, v.y);
        public static implicit operator UV3(Vector4 v) => new UV3 { x = v.x, y = v.y, z = v.z };
        public static implicit operator UV2(Vector4 v) => new UV2 { x = v.x, y = v.y };
        public static implicit operator Vector4(UV3 v) => new Vector4(v.x, v.y, v.z, 0);
        public static implicit operator Vector4(UV2 v) => new Vector4(v.x, v.y, 0, 0);
        public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2) ^ (z.GetHashCode() >> 2) ^ (w.GetHashCode() >> 1);
        public override bool Equals(object other) => other is Vector4 v && Equals(v);
        public bool Equals(Vector4 o) => x == o.x && y == o.y && z == o.z && w == o.w;
        public override string ToString() { var c = System.Globalization.CultureInfo.InvariantCulture.NumberFormat; return $"({x.ToString("F2", c)}, {y.ToString("F2", c)}, {z.ToString("F2", c)}, {w.ToString("F2", c)})"; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Quaternion : IEquatable<Quaternion>
    {
        public const float kEpsilon = 0.000001F;
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Quaternion identity => new Quaternion(0F, 0F, 0F, 1F);

        public static Quaternion operator *(Quaternion lhs, Quaternion rhs) => new Quaternion(
            lhs.w * rhs.x + lhs.x * rhs.w + lhs.y * rhs.z - lhs.z * rhs.y,
            lhs.w * rhs.y + lhs.y * rhs.w + lhs.z * rhs.x - lhs.x * rhs.z,
            lhs.w * rhs.z + lhs.z * rhs.w + lhs.x * rhs.y - lhs.y * rhs.x,
            lhs.w * rhs.w - lhs.x * rhs.x - lhs.y * rhs.y - lhs.z * rhs.z);
        public static Vector3 operator *(Quaternion rotation, Vector3 point)
        {
            float x = rotation.x * 2F, y = rotation.y * 2F, z = rotation.z * 2F;
            float xx = rotation.x * x, yy = rotation.y * y, zz = rotation.z * z, xy = rotation.x * y, xz = rotation.x * z, yz = rotation.y * z;
            float wx = rotation.w * x, wy = rotation.w * y, wz = rotation.w * z;
            Vector3 res;
            res.x = (1F - (yy + zz)) * point.x + (xy - wz) * point.y + (xz + wy) * point.z;
            res.y = (xy + wz) * point.x + (1F - (xx + zz)) * point.y + (yz - wx) * point.z;
            res.z = (xz - wy) * point.x + (yz + wx) * point.y + (1F - (xx + yy)) * point.z;
            return res;
        }
        public static Vector3 operator *(Quaternion rotation, UV3 point) => rotation * (Vector3)point;
        public static Quaternion operator *(UQ lhs, Quaternion rhs) => (Quaternion)lhs * rhs;
        public static Quaternion operator *(Quaternion lhs, UQ rhs) => lhs * (Quaternion)rhs;
        public static bool operator ==(Quaternion lhs, Quaternion rhs) => Dot(lhs, rhs) > 1.0f - kEpsilon;
        public static bool operator !=(Quaternion lhs, Quaternion rhs) => !(lhs == rhs);

        public static float Dot(Quaternion a, Quaternion b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
        public static float Angle(Quaternion a, Quaternion b) { float dot = MathF.Min(MathF.Abs(Dot(a, b)), 1.0F); return dot > 1.0f - kEpsilon ? 0.0f : MathF.Acos(dot) * 2.0F * Mathf.Rad2Deg; }
        public static Quaternion Normalize(Quaternion q) { float mag = MathF.Sqrt(Dot(q, q)); return mag < Mathf.Epsilon ? identity : new Quaternion(q.x / mag, q.y / mag, q.z / mag, q.w / mag); }
        public void Normalize() => this = Normalize(this);
        public Quaternion normalized => Normalize(this);
        public static Quaternion Inverse(Quaternion r) { float n = Dot(r, r); if (n < 1e-12f) return identity; return new Quaternion(-r.x / n, -r.y / n, -r.z / n, r.w / n); }
        public static Quaternion AngleAxis(float angle, Vector3 axis)
        {
            float m = axis.magnitude; if (m < 1e-6f) return identity;
            float h = angle * Mathf.Deg2Rad * 0.5f, s = MathF.Sin(h) / m;
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, MathF.Cos(h));
        }
        public static Quaternion Euler(float x, float y, float z)
        {
            float hx = x * Mathf.Deg2Rad * 0.5f, hy = y * Mathf.Deg2Rad * 0.5f, hz = z * Mathf.Deg2Rad * 0.5f;
            float sx = MathF.Sin(hx), cx = MathF.Cos(hx), sy = MathF.Sin(hy), cy = MathF.Cos(hy), sz = MathF.Sin(hz), cz = MathF.Cos(hz);
            return new Quaternion(
                cy * sx * cz + sy * cx * sz,
                sy * cx * cz - cy * sx * sz,
                cy * cx * sz - sy * sx * cz,
                cy * cx * cz + sy * sx * sz);
        }
        public static Quaternion Euler(Vector3 e) => Euler(e.x, e.y, e.z);
        public Vector3 eulerAngles
        {
            get
            {
                float sinX = 2f * (w * x - y * z);
                float ex = MathF.Abs(sinX) >= 1f ? MathF.CopySign(Mathf.PI / 2f, sinX) : MathF.Asin(sinX);
                float ey, ez;
                if (MathF.Abs(sinX) < 0.99999f)
                {
                    ey = MathF.Atan2(2f * (w * y + x * z), 1f - 2f * (x * x + y * y));
                    ez = MathF.Atan2(2f * (w * z + x * y), 1f - 2f * (x * x + z * z));
                }
                else { ey = MathF.Atan2(-2f * (x * z - w * y), 1f - 2f * (y * y + z * z)); ez = 0f; }
                static float Wrap(float d) { d %= 360f; return d < 0 ? d + 360f : d; }
                return new Vector3(Wrap(ex * Mathf.Rad2Deg), Wrap(ey * Mathf.Rad2Deg), Wrap(ez * Mathf.Rad2Deg));
            }
            set => this = Euler(value);
        }
        public static Quaternion FromToRotation(Vector3 fromDirection, Vector3 toDirection)
        {
            Vector3 f = fromDirection.normalized, t = toDirection.normalized;
            float d = Vector3.Dot(f, t);
            if (d >= 1f - 1e-6f) return identity;
            if (d <= -1f + 1e-6f)
            {
                Vector3 axis = Vector3.Cross(Vector3.right, f); if (axis.sqrMagnitude < 1e-6f) axis = Vector3.Cross(Vector3.up, f);
                return AngleAxis(180f, axis.normalized);
            }
            Vector3 c = Vector3.Cross(f, t); float s = MathF.Sqrt((1f + d) * 2f), inv = 1f / s;
            return new Quaternion(c.x * inv, c.y * inv, c.z * inv, s * 0.5f);
        }
        public static Quaternion LookRotation(Vector3 forward) => LookRotation(forward, Vector3.up);
        public static Quaternion LookRotation(Vector3 forward, Vector3 upwards)
        {
            Vector3 f = forward.normalized; if (f.sqrMagnitude < 1e-12f) return identity;
            Vector3 r = Vector3.Cross(upwards, f);
            if (r.sqrMagnitude < 1e-12f) return FromToRotation(Vector3.forward, f);
            r = r.normalized; Vector3 u = Vector3.Cross(f, r);
            float m00 = r.x, m01 = u.x, m02 = f.x, m10 = r.y, m11 = u.y, m12 = f.y, m20 = r.z, m21 = u.z, m22 = f.z;
            float tr = m00 + m11 + m22; Quaternion q;
            if (tr > 0f) { float s = MathF.Sqrt(tr + 1f) * 2f; q = new Quaternion((m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, 0.25f * s); }
            else if (m00 > m11 && m00 > m22) { float s = MathF.Sqrt(1f + m00 - m11 - m22) * 2f; q = new Quaternion(0.25f * s, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s); }
            else if (m11 > m22) { float s = MathF.Sqrt(1f + m11 - m00 - m22) * 2f; q = new Quaternion((m01 + m10) / s, 0.25f * s, (m12 + m21) / s, (m02 - m20) / s); }
            else { float s = MathF.Sqrt(1f + m22 - m00 - m11) * 2f; q = new Quaternion((m02 + m20) / s, (m12 + m21) / s, 0.25f * s, (m10 - m01) / s); }
            return Normalize(q);
        }
        public static Quaternion SlerpUnclamped(Quaternion a, Quaternion b, float t)
        {
            float cos = Dot(a, b);
            if (cos < 0f) { cos = -cos; b = new Quaternion(-b.x, -b.y, -b.z, -b.w); }
            float k0, k1;
            if (cos > 0.9995f) { k0 = 1f - t; k1 = t; }
            else { float th = MathF.Acos(cos), s = MathF.Sin(th); k0 = MathF.Sin((1f - t) * th) / s; k1 = MathF.Sin(t * th) / s; }
            return Normalize(new Quaternion(a.x * k0 + b.x * k1, a.y * k0 + b.y * k1, a.z * k0 + b.z * k1, a.w * k0 + b.w * k1));
        }
        public static Quaternion Slerp(Quaternion a, Quaternion b, float t) => SlerpUnclamped(a, b, Mathf.Clamp01(t));
        public static Quaternion LerpUnclamped(Quaternion a, Quaternion b, float t)
        {
            if (Dot(a, b) < 0f) b = new Quaternion(-b.x, -b.y, -b.z, -b.w);
            return Normalize(new Quaternion(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t, a.w + (b.w - a.w) * t));
        }
        public static Quaternion Lerp(Quaternion a, Quaternion b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));
        public static Quaternion RotateTowards(Quaternion from, Quaternion to, float maxDegreesDelta)
        {
            float angle = Angle(from, to); if (angle == 0.0f) return to;
            return SlerpUnclamped(from, to, MathF.Min(1.0f, maxDegreesDelta / angle));
        }
        public void ToAngleAxis(out float angle, out Vector3 axis)
        {
            var q = Normalize(this); if (q.w < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            angle = 2f * MathF.Acos(Mathf.Clamp(q.w, -1f, 1f)) * Mathf.Rad2Deg; float s = MathF.Sqrt(1f - q.w * q.w);
            axis = s < 1e-4f ? Vector3.right : new Vector3(q.x / s, q.y / s, q.z / s);
        }

        public static implicit operator UQ(Quaternion q) => Unsafe.As<Quaternion, UQ>(ref q);
        public static implicit operator Quaternion(UQ q) => Unsafe.As<UQ, Quaternion>(ref q);
        public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2) ^ (z.GetHashCode() >> 2) ^ (w.GetHashCode() >> 1);
        public override bool Equals(object other) => other is Quaternion q && Equals(q);
        public bool Equals(Quaternion o) => x == o.x && y == o.y && z == o.z && w == o.w;
        public override string ToString() { var c = System.Globalization.CultureInfo.InvariantCulture.NumberFormat; return $"({x.ToString("F5", c)}, {y.ToString("F5", c)}, {z.ToString("F5", c)}, {w.ToString("F5", c)})"; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Matrix4x4 : IEquatable<Matrix4x4>
    {
        public float m00, m10, m20, m30, m01, m11, m21, m31, m02, m12, m22, m32, m03, m13, m23, m33;

        public Matrix4x4(Vector4 c0, Vector4 c1, Vector4 c2, Vector4 c3)
        {
            m00 = c0.x; m01 = c1.x; m02 = c2.x; m03 = c3.x;
            m10 = c0.y; m11 = c1.y; m12 = c2.y; m13 = c3.y;
            m20 = c0.z; m21 = c1.z; m22 = c2.z; m23 = c3.z;
            m30 = c0.w; m31 = c1.w; m32 = c2.w; m33 = c3.w;
        }
        public float this[int row, int column] { get => this[row + column * 4]; set => this[row + column * 4] = value; }
        public float this[int index]
        {
            get => index switch { 0 => m00, 1 => m10, 2 => m20, 3 => m30, 4 => m01, 5 => m11, 6 => m21, 7 => m31, 8 => m02, 9 => m12, 10 => m22, 11 => m32, 12 => m03, 13 => m13, 14 => m23, 15 => m33, _ => throw new IndexOutOfRangeException("Invalid matrix index!") };
            set
            {
                switch (index)
                {
                    case 0: m00 = value; break; case 1: m10 = value; break; case 2: m20 = value; break; case 3: m30 = value; break;
                    case 4: m01 = value; break; case 5: m11 = value; break; case 6: m21 = value; break; case 7: m31 = value; break;
                    case 8: m02 = value; break; case 9: m12 = value; break; case 10: m22 = value; break; case 11: m32 = value; break;
                    case 12: m03 = value; break; case 13: m13 = value; break; case 14: m23 = value; break; case 15: m33 = value; break;
                    default: throw new IndexOutOfRangeException("Invalid matrix index!");
                }
            }
        }
        public static Matrix4x4 zero => default;
        public static Matrix4x4 identity => new Matrix4x4 { m00 = 1, m11 = 1, m22 = 1, m33 = 1 };
        public Vector4 GetColumn(int i) => new Vector4(this[0, i], this[1, i], this[2, i], this[3, i]);
        public Vector4 GetRow(int i) => new Vector4(this[i, 0], this[i, 1], this[i, 2], this[i, 3]);
        public void SetColumn(int i, Vector4 c) { this[0, i] = c.x; this[1, i] = c.y; this[2, i] = c.z; this[3, i] = c.w; }
        public void SetRow(int i, Vector4 r) { this[i, 0] = r.x; this[i, 1] = r.y; this[i, 2] = r.z; this[i, 3] = r.w; }

        public static Matrix4x4 operator *(Matrix4x4 l, Matrix4x4 r)
        {
            Matrix4x4 res;
            res.m00 = l.m00 * r.m00 + l.m01 * r.m10 + l.m02 * r.m20 + l.m03 * r.m30;
            res.m01 = l.m00 * r.m01 + l.m01 * r.m11 + l.m02 * r.m21 + l.m03 * r.m31;
            res.m02 = l.m00 * r.m02 + l.m01 * r.m12 + l.m02 * r.m22 + l.m03 * r.m32;
            res.m03 = l.m00 * r.m03 + l.m01 * r.m13 + l.m02 * r.m23 + l.m03 * r.m33;
            res.m10 = l.m10 * r.m00 + l.m11 * r.m10 + l.m12 * r.m20 + l.m13 * r.m30;
            res.m11 = l.m10 * r.m01 + l.m11 * r.m11 + l.m12 * r.m21 + l.m13 * r.m31;
            res.m12 = l.m10 * r.m02 + l.m11 * r.m12 + l.m12 * r.m22 + l.m13 * r.m32;
            res.m13 = l.m10 * r.m03 + l.m11 * r.m13 + l.m12 * r.m23 + l.m13 * r.m33;
            res.m20 = l.m20 * r.m00 + l.m21 * r.m10 + l.m22 * r.m20 + l.m23 * r.m30;
            res.m21 = l.m20 * r.m01 + l.m21 * r.m11 + l.m22 * r.m21 + l.m23 * r.m31;
            res.m22 = l.m20 * r.m02 + l.m21 * r.m12 + l.m22 * r.m22 + l.m23 * r.m32;
            res.m23 = l.m20 * r.m03 + l.m21 * r.m13 + l.m22 * r.m23 + l.m23 * r.m33;
            res.m30 = l.m30 * r.m00 + l.m31 * r.m10 + l.m32 * r.m20 + l.m33 * r.m30;
            res.m31 = l.m30 * r.m01 + l.m31 * r.m11 + l.m32 * r.m21 + l.m33 * r.m31;
            res.m32 = l.m30 * r.m02 + l.m31 * r.m12 + l.m32 * r.m22 + l.m33 * r.m32;
            res.m33 = l.m30 * r.m03 + l.m31 * r.m13 + l.m32 * r.m23 + l.m33 * r.m33;
            return res;
        }
        public static Matrix4x4 operator *(UM l, Matrix4x4 r) => (Matrix4x4)l * r;
        public static Matrix4x4 operator *(Matrix4x4 l, UM r) => l * (Matrix4x4)r;
        public static Vector4 operator *(Matrix4x4 l, Vector4 v) => new Vector4(
            l.m00 * v.x + l.m01 * v.y + l.m02 * v.z + l.m03 * v.w, l.m10 * v.x + l.m11 * v.y + l.m12 * v.z + l.m13 * v.w,
            l.m20 * v.x + l.m21 * v.y + l.m22 * v.z + l.m23 * v.w, l.m30 * v.x + l.m31 * v.y + l.m32 * v.z + l.m33 * v.w);
        public static bool operator ==(Matrix4x4 a, Matrix4x4 b) => a.Equals(b);
        public static bool operator !=(Matrix4x4 a, Matrix4x4 b) => !a.Equals(b);

        public Vector3 MultiplyPoint(Vector3 p)
        {
            float x = m00 * p.x + m01 * p.y + m02 * p.z + m03, y = m10 * p.x + m11 * p.y + m12 * p.z + m13, z = m20 * p.x + m21 * p.y + m22 * p.z + m23;
            float w = 1F / (m30 * p.x + m31 * p.y + m32 * p.z + m33); return new Vector3(x * w, y * w, z * w);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector3 MultiplyPoint3x4(Vector3 p) => new Vector3(m00 * p.x + m01 * p.y + m02 * p.z + m03, m10 * p.x + m11 * p.y + m12 * p.z + m13, m20 * p.x + m21 * p.y + m22 * p.z + m23);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector3 MultiplyVector(Vector3 v) => new Vector3(m00 * v.x + m01 * v.y + m02 * v.z, m10 * v.x + m11 * v.y + m12 * v.z, m20 * v.x + m21 * v.y + m22 * v.z);

        public Matrix4x4 transpose => new Matrix4x4
        {
            m00 = m00, m01 = m10, m02 = m20, m03 = m30, m10 = m01, m11 = m11, m12 = m21, m13 = m31,
            m20 = m02, m21 = m12, m22 = m22, m23 = m32, m30 = m03, m31 = m13, m32 = m23, m33 = m33
        };
        public float determinant
        {
            get
            {
                float a = m00, b = m01, c = m02, d = m03, e = m10, f = m11, g = m12, h = m13, i = m20, j = m21, k = m22, l = m23, m = m30, n = m31, o = m32, p = m33;
                float kp_lo = k * p - l * o, jp_ln = j * p - l * n, jo_kn = j * o - k * n, ip_lm = i * p - l * m, io_km = i * o - k * m, in_jm = i * n - j * m;
                return a * (f * kp_lo - g * jp_ln + h * jo_kn) - b * (e * kp_lo - g * ip_lm + h * io_km) + c * (e * jp_ln - f * ip_lm + h * in_jm) - d * (e * jo_kn - f * io_km + g * in_jm);
            }
        }
        public Matrix4x4 inverse => Inverse(this);
        public static Matrix4x4 Inverse(Matrix4x4 mat)
        {
            float a = mat.m00, b = mat.m01, c = mat.m02, d = mat.m03, e = mat.m10, f = mat.m11, g = mat.m12, h = mat.m13;
            float i = mat.m20, j = mat.m21, k = mat.m22, l = mat.m23, m = mat.m30, n = mat.m31, o = mat.m32, p = mat.m33;
            float kp_lo = k * p - l * o, jp_ln = j * p - l * n, jo_kn = j * o - k * n, ip_lm = i * p - l * m, io_km = i * o - k * m, in_jm = i * n - j * m;
            float a11 = +(f * kp_lo - g * jp_ln + h * jo_kn), a12 = -(e * kp_lo - g * ip_lm + h * io_km), a13 = +(e * jp_ln - f * ip_lm + h * in_jm), a14 = -(e * jo_kn - f * io_km + g * in_jm);
            float det = a * a11 + b * a12 + c * a13 + d * a14;
            if (MathF.Abs(det) < float.Epsilon) return zero;
            float invDet = 1.0f / det;
            Matrix4x4 r;
            r.m00 = a11 * invDet; r.m10 = a12 * invDet; r.m20 = a13 * invDet; r.m30 = a14 * invDet;
            r.m01 = -(b * kp_lo - c * jp_ln + d * jo_kn) * invDet; r.m11 = +(a * kp_lo - c * ip_lm + d * io_km) * invDet;
            r.m21 = -(a * jp_ln - b * ip_lm + d * in_jm) * invDet; r.m31 = +(a * jo_kn - b * io_km + c * in_jm) * invDet;
            float gp_ho = g * p - h * o, fp_hn = f * p - h * n, fo_gn = f * o - g * n, ep_hm = e * p - h * m, eo_gm = e * o - g * m, en_fm = e * n - f * m;
            r.m02 = +(b * gp_ho - c * fp_hn + d * fo_gn) * invDet; r.m12 = -(a * gp_ho - c * ep_hm + d * eo_gm) * invDet;
            r.m22 = +(a * fp_hn - b * ep_hm + d * en_fm) * invDet; r.m32 = -(a * fo_gn - b * eo_gm + c * en_fm) * invDet;
            float gl_hk = g * l - h * k, fl_hj = f * l - h * j, fk_gj = f * k - g * j, el_hi = e * l - h * i, ek_gi = e * k - g * i, ej_fi = e * j - f * i;
            r.m03 = -(b * gl_hk - c * fl_hj + d * fk_gj) * invDet; r.m13 = +(a * gl_hk - c * el_hi + d * ek_gi) * invDet;
            r.m23 = -(a * fl_hj - b * el_hi + d * ej_fi) * invDet; r.m33 = +(a * fk_gj - b * ek_gi + c * ej_fi) * invDet;
            return r;
        }
        public static Matrix4x4 Translate(Vector3 v) => new Matrix4x4 { m00 = 1, m11 = 1, m22 = 1, m33 = 1, m03 = v.x, m13 = v.y, m23 = v.z };
        public static Matrix4x4 Scale(Vector3 v) => new Matrix4x4 { m00 = v.x, m11 = v.y, m22 = v.z, m33 = 1 };
        public static Matrix4x4 Rotate(Quaternion q)
        {
            float x = q.x * 2.0F, y = q.y * 2.0F, z = q.z * 2.0F, xx = q.x * x, yy = q.y * y, zz = q.z * z, xy = q.x * y, xz = q.x * z, yz = q.y * z, wx = q.w * x, wy = q.w * y, wz = q.w * z;
            Matrix4x4 m;
            m.m00 = 1.0f - (yy + zz); m.m10 = xy + wz; m.m20 = xz - wy; m.m30 = 0.0F;
            m.m01 = xy - wz; m.m11 = 1.0f - (xx + zz); m.m21 = yz + wx; m.m31 = 0.0F;
            m.m02 = xz + wy; m.m12 = yz - wx; m.m22 = 1.0f - (xx + yy); m.m32 = 0.0F;
            m.m03 = 0.0F; m.m13 = 0.0F; m.m23 = 0.0F; m.m33 = 1.0F;
            return m;
        }
        public static Matrix4x4 TRS(Vector3 pos, Quaternion q, Vector3 s)
        {
            var m = Rotate(q);
            m.m00 *= s.x; m.m10 *= s.x; m.m20 *= s.x;
            m.m01 *= s.y; m.m11 *= s.y; m.m21 *= s.y;
            m.m02 *= s.z; m.m12 *= s.z; m.m22 *= s.z;
            m.m03 = pos.x; m.m13 = pos.y; m.m23 = pos.z;
            return m;
        }
        public static Matrix4x4 Perspective(float fov, float aspect, float zNear, float zFar) => UM.Perspective(fov, aspect, zNear, zFar);
        public Vector3 lossyScale => new Vector3(new Vector3(m00, m10, m20).magnitude, new Vector3(m01, m11, m21).magnitude, new Vector3(m02, m12, m22).magnitude);
        public Quaternion rotation => Quaternion.LookRotation(new Vector3(m02, m12, m22), new Vector3(m01, m11, m21));
        public bool isIdentity => this == identity;

        public static implicit operator UM(Matrix4x4 m) => Unsafe.As<Matrix4x4, UM>(ref m);
        public static implicit operator Matrix4x4(UM m) => Unsafe.As<UM, Matrix4x4>(ref m);
        public override int GetHashCode() => GetColumn(0).GetHashCode() ^ (GetColumn(1).GetHashCode() << 2) ^ (GetColumn(2).GetHashCode() >> 2) ^ (GetColumn(3).GetHashCode() >> 1);
        public override bool Equals(object other) => other is Matrix4x4 m && Equals(m);
        public bool Equals(Matrix4x4 o) => GetColumn(0).Equals(o.GetColumn(0)) && GetColumn(1).Equals(o.GetColumn(1)) && GetColumn(2).Equals(o.GetColumn(2)) && GetColumn(3).Equals(o.GetColumn(3));
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Color : IEquatable<Color>
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public Color(float r, float g, float b) { this.r = r; this.g = g; this.b = b; a = 1.0F; }
        public static Color red => new Color(1F, 0F, 0F, 1F);
        public static Color green => new Color(0F, 1F, 0F, 1F);
        public static Color blue => new Color(0F, 0F, 1F, 1F);
        public static Color white => new Color(1F, 1F, 1F, 1F);
        public static Color black => new Color(0F, 0F, 0F, 1F);
        public static Color yellow => new Color(1F, 235F / 255F, 4F / 255F, 1F);
        public static Color cyan => new Color(0F, 1F, 1F, 1F);
        public static Color magenta => new Color(1F, 0F, 1F, 1F);
        public static Color gray => new Color(.5F, .5F, .5F, 1F);
        public static Color grey => new Color(.5F, .5F, .5F, 1F);
        public static Color clear => new Color(0F, 0F, 0F, 0F);
        public float grayscale => 0.299F * r + 0.587F * g + 0.114F * b;
        public float maxColorComponent => MathF.Max(MathF.Max(r, g), b);
        public float this[int index]
        {
            get => index switch { 0 => r, 1 => g, 2 => b, 3 => a, _ => throw new IndexOutOfRangeException("Invalid Color index!") };
            set { switch (index) { case 0: r = value; break; case 1: g = value; break; case 2: b = value; break; case 3: a = value; break; default: throw new IndexOutOfRangeException("Invalid Color index!"); } }
        }
        public static Color Lerp(Color a, Color b, float t) { t = Mathf.Clamp01(t); return new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t); }
        public static Color LerpUnclamped(Color a, Color b, float t) => new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t);
        public static Color operator +(Color a, Color b) => new Color(a.r + b.r, a.g + b.g, a.b + b.b, a.a + b.a);
        public static Color operator -(Color a, Color b) => new Color(a.r - b.r, a.g - b.g, a.b - b.b, a.a - b.a);
        public static Color operator *(Color a, Color b) => new Color(a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a);
        public static Color operator *(Color a, float b) => new Color(a.r * b, a.g * b, a.b * b, a.a * b);
        public static Color operator *(float b, Color a) => new Color(a.r * b, a.g * b, a.b * b, a.a * b);
        public static Color operator /(Color a, float b) => new Color(a.r / b, a.g / b, a.b / b, a.a / b);
        public static bool operator ==(Color l, Color r) => (Vector4)l == (Vector4)r;
        public static bool operator !=(Color l, Color r) => !(l == r);
        public static implicit operator Vector4(Color c) => new Vector4(c.r, c.g, c.b, c.a);
        public static implicit operator Color(Vector4 v) => new Color(v.x, v.y, v.z, v.w);
        public static implicit operator UC(Color c) => Unsafe.As<Color, UC>(ref c);
        public static implicit operator Color(UC c) => Unsafe.As<UC, Color>(ref c);
        public static implicit operator UnityEngine.Color32(Color c) => new UnityEngine.Color32((byte)Math.Round(Mathf.Clamp01(c.r) * 255f), (byte)Math.Round(Mathf.Clamp01(c.g) * 255f), (byte)Math.Round(Mathf.Clamp01(c.b) * 255f), (byte)Math.Round(Mathf.Clamp01(c.a) * 255f));
        public static void RGBToHSV(Color rgbColor, out float H, out float S, out float V) => UC.RGBToHSV(rgbColor, out H, out S, out V);
        public static Color HSVToRGB(float H, float S, float V) => UC.HSVToRGB(H, S, V);
        public override int GetHashCode() => ((Vector4)this).GetHashCode();
        public override bool Equals(object other) => other is Color c && Equals(c);
        public bool Equals(Color o) => r == o.r && g == o.g && b == o.b && a == o.a;
        public override string ToString() { var c = System.Globalization.CultureInfo.InvariantCulture.NumberFormat; return $"RGBA({r.ToString("F3", c)}, {g.ToString("F3", c)}, {b.ToString("F3", c)}, {a.ToString("F3", c)})"; }
    }

    public static unsafe class Mem
    {
        public static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int> I(int[] a) => a == null ? null : Write<int, int>((ReadOnlySpan<int>)a);
        public static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int> I(System.Collections.Generic.List<int> l) => l == null ? null : Write<int, int>(l);
        public static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.BoneWeight> W(BoneWeight[] a) => a == null ? null : Write<BoneWeight, UnityEngine.BoneWeight>((ReadOnlySpan<BoneWeight>)a);
        static void* Data(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase a) => (byte*)a.Pointer + 4 * IntPtr.Size;
        public static void Fill<TD, TS>(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<TD> a, int start, int count, TS v) where TD : unmanaged where TS : unmanaged
        {
            if (a == null || sizeof(TS) != sizeof(TD) || start < 0 || count < 0 || start > a.Length - count) return;
            TD* d = (TD*)Data(a) + start; TD x = *(TD*)&v;
            for (int i = 0; i < count; i++) d[i] = x;
        }
        public static void Fill<TD, TS>(Il2CppSystem.Collections.Generic.List<TD> l, int start, int count, TS v) where TD : unmanaged where TS : unmanaged
        {
            if (l == null || start < 0 || count < 0 || start > l._size - count) return;
            Fill<TD, TS>(l._items, start, count, v);
        }
        public static void Put<TD, TS>(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<TD> a, int start, ReadOnlySpan<TS> s) where TD : unmanaged where TS : unmanaged
        {
            if (a == null || sizeof(TS) != sizeof(TD) || start < 0 || start > a.Length - s.Length) return;
            fixed (TS* src = s) Buffer.MemoryCopy(src, (TD*)Data(a) + start, (long)s.Length * sizeof(TD), (long)s.Length * sizeof(TS));
        }
        public static void Get<TS, TD>(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<TS> a, int start, Span<TD> d) where TD : unmanaged where TS : unmanaged
        {
            if (a == null || sizeof(TS) != sizeof(TD) || start < 0 || start > a.Length - d.Length) return;
            fixed (TD* dst = d) Buffer.MemoryCopy((TS*)Data(a) + start, dst, (long)d.Length * sizeof(TD), (long)d.Length * sizeof(TS));
        }
        public static void Copy<T>(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<T> src, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<T> dst, int dstStart, int count) where T : unmanaged
        {
            if (src == null || dst == null || count < 0 || count > src.Length || dstStart < 0 || dstStart > dst.Length - count) return;
            Buffer.MemoryCopy(Data(src), (T*)Data(dst) + dstStart, (long)count * sizeof(T), (long)count * sizeof(T));
        }
        public static TD[] Read<TS, TD>(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<TS> a, int count = -1) where TS : unmanaged where TD : unmanaged
        {
            if (a == null) return null;
            int n = a.Length; if (count >= 0 && count < n) n = count;
            var r = new TD[n];
            if (n > 0) fixed (TD* d = r) Buffer.MemoryCopy(Data(a), d, (long)n * sizeof(TD), (long)n * sizeof(TS));
            return r;
        }
        public static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<TD> Write<TS, TD>(ReadOnlySpan<TS> s) where TS : unmanaged where TD : unmanaged
        {
            var r = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<TD>(s.Length);
            if (s.Length > 0) fixed (TS* src = s) Buffer.MemoryCopy(src, Data(r), (long)s.Length * sizeof(TD), (long)s.Length * sizeof(TS));
            return r;
        }
        public static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<TD> Write<TS, TD>(System.Collections.Generic.List<TS> l) where TS : unmanaged where TD : unmanaged
            => Write<TS, TD>((ReadOnlySpan<TS>)CollectionsMarshal.AsSpan(l));
        public static TD[] Read<TS, TD>(Il2CppSystem.Collections.Generic.List<TS> l) where TS : unmanaged where TD : unmanaged
            => l == null ? null : Read<TS, TD>(l._items, l._size);
    }

    public static class FastArrays
    {
        static readonly System.Collections.Generic.Dictionary<long, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UV4>> slots4 = new System.Collections.Generic.Dictionary<long, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UV4>>();
        static readonly System.Collections.Generic.Dictionary<long, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UV3>> slots3 = new System.Collections.Generic.Dictionary<long, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UV3>>();
        public static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UV3> Slot3(int n, int slot)
        {
            long key = ((long)slot << 32) | (uint)n;
            if (!slots3.TryGetValue(key, out var r)) { if (slots3.Count > 64) slots3.Clear(); r = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UV3>(n); slots3[key] = r; }
            return r;
        }
        static readonly System.Collections.Generic.Dictionary<int, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.BoneWeight>> bwPool = new System.Collections.Generic.Dictionary<int, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.BoneWeight>>();
        static readonly System.Collections.Generic.Dictionary<int, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UM>> bpPool = new System.Collections.Generic.Dictionary<int, Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UM>>();
        public static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.BoneWeight> WReuse(BoneWeight[] a)
        {
            if (a == null) return null;
            if (!bwPool.TryGetValue(a.Length, out var r)) { if (bwPool.Count >= 12) bwPool.Clear(); r = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.BoneWeight>(a.Length); bwPool[a.Length] = r; }
            Mem.Put(r, 0, (ReadOnlySpan<BoneWeight>)a);
            return r;
        }
        public static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UM> UReuse(this Matrix4x4[] a)
        {
            if (a == null) return null;
            if (!bpPool.TryGetValue(a.Length, out var r)) { if (bpPool.Count >= 12) bpPool.Clear(); r = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UM>(a.Length); bpPool[a.Length] = r; }
            Mem.Put(r, 0, (ReadOnlySpan<Matrix4x4>)a);
            return r;
        }
        public static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UV3> U(this Vector3[] a, int slot)
        {
            if (a == null) return null;
            var r = Slot3(a.Length, slot);
            Mem.Put(r, 0, (ReadOnlySpan<Vector3>)a);
            return r;
        }
        public static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UV4> U(this Vector4[] a, int slot)
        {
            if (a == null) return null;
            long key = ((long)slot << 32) | (uint)a.Length;
            if (!slots4.TryGetValue(key, out var r)) { r = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UV4>(a.Length); slots4[key] = r; }
            Mem.Put(r, 0, (ReadOnlySpan<Vector4>)a);
            return r;
        }
        public static Vector3[] F(this Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UV3> a) => Mem.Read<UV3, Vector3>(a);
        public static Vector2[] F(this Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UV2> a) => Mem.Read<UV2, Vector2>(a);
        public static Vector4[] F(this Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UV4> a) => Mem.Read<UV4, Vector4>(a);
        public static Color[] F(this Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UC> a) => Mem.Read<UC, Color>(a);
        public static Matrix4x4[] F(this Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UM> a) => Mem.Read<UM, Matrix4x4>(a);
        public static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UV3> U(this Vector3[] a) => a == null ? null : Mem.Write<Vector3, UV3>((ReadOnlySpan<Vector3>)a);
        public static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UV2> U(this Vector2[] a) => a == null ? null : Mem.Write<Vector2, UV2>((ReadOnlySpan<Vector2>)a);
        public static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UV4> U(this Vector4[] a) => a == null ? null : Mem.Write<Vector4, UV4>((ReadOnlySpan<Vector4>)a);
        public static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UC> U(this Color[] a) => a == null ? null : Mem.Write<Color, UC>((ReadOnlySpan<Color>)a);
        public static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UM> U(this Matrix4x4[] a) => a == null ? null : Mem.Write<Matrix4x4, UM>((ReadOnlySpan<Matrix4x4>)a);
        public static Il2CppSystem.Collections.Generic.List<UV3> U(this System.Collections.Generic.List<Vector3> l)
        { if (l == null) return null; var r = new Il2CppSystem.Collections.Generic.List<UV3>(l.Count); foreach (var v in l) r.Add(v); return r; }
        public static Il2CppSystem.Collections.Generic.List<UV2> U(this System.Collections.Generic.List<Vector2> l)
        { if (l == null) return null; var r = new Il2CppSystem.Collections.Generic.List<UV2>(l.Count); foreach (var v in l) r.Add(v); return r; }
        public static Il2CppSystem.Collections.Generic.List<UV4> U(this System.Collections.Generic.List<Vector4> l)
        { if (l == null) return null; var r = new Il2CppSystem.Collections.Generic.List<UV4>(l.Count); foreach (var v in l) r.Add(v); return r; }
        public static Il2CppSystem.Collections.Generic.List<UC> U(this System.Collections.Generic.List<Color> l)
        { if (l == null) return null; var r = new Il2CppSystem.Collections.Generic.List<UC>(l.Count); foreach (var v in l) r.Add(v); return r; }
    }
}
