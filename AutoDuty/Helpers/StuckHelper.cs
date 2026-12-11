using AutoDuty.IPC;
using ECommons.DalamudServices;
using ECommons.Throttlers;
using System.Numerics;
using AutoDuty.Logging;

namespace AutoDuty.Helpers
{
    using System;

    internal static class StuckHelper
    {
        internal static Vector3 LastPosition = Vector3.Zero;
        internal static long LastPositionUpdate = 0;

        internal static long    LastStuckPositionUpdate = 0;

        private static byte counter = 0;
        private static int  index   = 0;

        internal static void ResetMovement()
        {
            LastPosition = Player.Position;
            LastPositionUpdate = Environment.TickCount64;
        }

        internal static bool IsStuck(out byte count)
        {
            count = 0;
            if (!Player.Available) 
                return false;

            if (!VNavmesh_IPCSubscriber.Path_IsRunning || VNavmesh_IPCSubscriber.SimpleMove_PathfindInProgress ||
                Vector3.DistanceSquared(LastPosition, Player.Position) > 1f)
                ResetMovement();

            if (Environment.TickCount64 - LastPositionUpdate > Configuration.DutyConfig.Stuck.MinStuckTime && EzThrottler.Throttle("RequeueMoveTo", 1000))
            {
                LastStuckPositionUpdate = Environment.TickCount64;

                count = counter++;
                index = Plugin.indexer;
                ADLogging.Debug($"Stuck pathfinding: " + count);
                return true;
            }

            if (Environment.TickCount64 - LastStuckPositionUpdate > Configuration.DutyConfig.Stuck.MinStuckTime * 10)
            {
                if (!Configuration.DutyConfig.Stuck.StuckOnStep || Plugin.indexer != index)
                    ResetCounter();
            }

            return false;
        }

        private static void ResetCounter() => 
            counter = 0;
    }
}
