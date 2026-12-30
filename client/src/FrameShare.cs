using System;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static class FrameShare
    {
        sealed class Meter
        {
            int frame = -10, before = -10; double ms, msBefore;
            internal void Add(double t)
            {
                int f = Time.frameCount;
                if (f != frame) { before = frame; msBefore = ms; frame = f; ms = 0; }
                ms += t;
            }
            internal double Now => Time.frameCount == frame ? ms : 0;
            internal double Recent { get { int f = Time.frameCount; double a = f - frame <= 1 ? ms : 0, b = f - before <= 1 ? msBefore : 0; return Math.Max(a, b); } }
        }
        static readonly Meter hits = new Meter(), follow = new Meter(); static int held;
        internal static void Used(double t) => hits.Add(t);
        internal static void Follow(double t) => follow.Add(t);
        internal static bool HitNow => hits.Now > 1.0;
        static double Taken => hits.Recent + follow.Recent;
        internal static bool Busy => Taken > 1.0;
        static int pieceFrame = -10; static double pieceMs;
        internal static void Made(double t) { pieceFrame = Time.frameCount; pieceMs = t; }
        static double Pieces => Time.frameCount - pieceFrame <= 1 ? pieceMs : 0;
        internal static bool BusyForBlood => Taken + Pieces > 1.0;
        static double Left(double limit, double t) => t <= 1.0 ? limit : Math.Max(limit * 0.25, limit - (t - 1.0));
        internal static double Of(double limit) => Left(limit, Taken + Pieces);
        internal static double OfFollow(double limit) => Left(limit, hits.Recent + Pieces);
        internal static bool Hold() { if (!Busy || held >= 5) { held = 0; return false; } held++; return true; }
    }
}
