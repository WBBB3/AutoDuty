using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading.Tasks;
using AutoDuty.IPC;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;

namespace AutoDuty.Helpers;

internal sealed class GroundPathRecovery
{
    private readonly Vector3 start;
    private readonly Vector3 destination;
    private readonly PriorityQueue<(int X, int Z), float> pending = new();
    private readonly Dictionary<(int X, int Z), (Vector3 Position, float Cost, (int X, int Z) Parent)> nodes = [];
    private readonly HashSet<(int X, int Z)> visited = [];
    private Task<List<Vector3>>? meshPath;
    private (int X, int Z) meshCandidate;
    private float meshCandidateDistance = float.MaxValue;
    private int meshQueries;
    private string dropFailure = string.Empty;

    private GroundPathRecovery(Vector3 start, Vector3 destination)
    {
        this.destination = destination;
        if (!float.IsFinite(start.X + start.Y + start.Z + destination.X + destination.Y + destination.Z))
        {
            this.FailureReason = "Route coordinates are not finite";
            this.IsComplete = true;
            return;
        }

        if (GetGround(start, 3f) is not { } groundStart || Vector3.Distance(start, groundStart) > 1.5f)
        {
            this.FailureReason = $"Player is not close to walkable ground: {start}";
            this.IsComplete = true;
            return;
        }

        this.start = groundStart;
        this.meshCandidateDistance = Vector3.Distance(groundStart, destination);
        if (FindDropPath(groundStart, destination, out string dropFailure) is { } dropPath)
        {
            this.Path = dropPath;
            this.IsDrop = true;
            this.IsComplete = true;
            return;
        }
        this.dropFailure = dropFailure;
        this.nodes[(0, 0)] = (groundStart, 0, (0, 0));
        this.pending.Enqueue((0, 0), Vector3.Distance(groundStart, destination));
    }

    internal bool IsComplete { get; private set; }
    internal Vector3 StartPosition => this.start;
    internal bool IsDrop { get; private set; }
    internal bool IsFallbackDrop { get; private set; }
    internal List<Vector3>? Path { get; private set; }
    internal string FailureReason { get; private set; } = "Search limit reached or no ground connection";

    internal static GroundPathRecovery FindPath(Vector3 start, Vector3 destination)
    {
        var search = new GroundPathRecovery(start, destination);
        search.Update();
        return search;
    }

    internal void Update()
    {
        if (this.IsComplete)
            return;
        if (this.meshPath != null)
        {
            if (!this.meshPath.IsCompleted)
                return;
            if (this.meshPath.IsCompletedSuccessfully &&
                this.meshPath.Result is { Count: > 0 } tail &&
                Vector3.Distance(tail[^1], this.destination) <= 1f &&
                Vector3.Distance(tail[0], this.nodes[this.meshCandidate].Position) <= 2f)
            {
                this.CompletePath(this.meshCandidate);
                return;
            }
            if (this.meshPath.IsFaulted)
                this.FailureReason = $"Navmesh query failed: {this.meshPath.Exception?.GetBaseException().Message}";
            this.meshPath = null;
        }

        long started = Stopwatch.GetTimestamp();
        for (int budget = 0; budget < 12 && !this.IsComplete; budget++)
        {
            if (budget > 0 && Stopwatch.GetElapsedTime(started).TotalMilliseconds >= 2)
                return;
            if (this.visited.Count >= 2048 || !this.pending.TryDequeue(out var key, out _))
            {
                string termination = this.visited.Count >= 2048 ? "Search node limit reached" : "Ground search exhausted";
                // 同层地面完全找不到时，再退一步：目标确实在下方且落点高度附近有地面就允许直接落下去
                // （等同于路径数据里的 MoveTo args=false 长滑道用法）。
                if (this.TryFallbackDrop(out Vector3 fallbackLanding, out string fallbackFailure))
                {
                    this.Path = [fallbackLanding];
                    this.IsDrop = true;
                    this.IsFallbackDrop = true;
                    this.IsComplete = true;
                    return;
                }
                this.FailureReason = $"{termination}, visited={this.visited.Count}; last rejected candidate: {this.FailureReason}; drop rejected: {this.dropFailure}; fallback drop rejected: {fallbackFailure}";
                this.IsComplete = true;
                return;
            }
            if (!this.visited.Add(key))
                continue;

            var node = this.nodes[key];
            if (Vector3.Distance(node.Position, this.destination) < 3f &&
                this.TryConnect(node.Position, this.destination, out Vector3 end) &&
                Vector3.Distance(end, this.destination) <= 1f)
            {
                this.CompletePath(key, end);
                return;
            }

            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
            {
                var next = (X: key.X + x, Z: key.Z + z);
                if ((x == 0 && z == 0) || this.visited.Contains(next) ||
                    next.X * next.X + next.Z * next.Z > 43 * 43)
                    continue;

                Vector3 target = this.start + new Vector3(next.X * 1.5f, 0, next.Z * 1.5f);
                target.Y = node.Position.Y;
                if (!this.TryConnect(node.Position, target, out Vector3 ground))
                    continue;

                float cost = node.Cost + Vector3.Distance(node.Position, ground);
                if (this.nodes.TryGetValue(next, out var existing) && cost >= existing.Cost)
                    continue;
                this.nodes[next] = (ground, cost, key);
                this.pending.Enqueue(next, cost + Vector3.Distance(ground, this.destination));
            }

            float remaining = Vector3.Distance(node.Position, this.destination);
            if (remaining < this.meshCandidateDistance - 4f && this.meshQueries < 16)
            {
                this.meshCandidate = key;
                this.meshCandidateDistance = remaining;
                this.meshQueries++;
                try
                {
                    this.meshPath = VNavmesh_IPCSubscriber.Nav_Pathfind(node.Position, this.destination);
                }
                catch (Exception ex)
                {
                    this.FailureReason = $"Navmesh query failed: {ex.Message}";
                }
                return;
            }
        }
    }

    private void CompletePath((int X, int Z) key, Vector3? end = null)
    {
        List<Vector3> result = [];
        if (end is { } destinationPoint)
            result.Add(destinationPoint);
        for (var current = key; current != (0, 0); current = this.nodes[current].Parent)
            result.Add(this.nodes[current].Position);
        result.Reverse();
        this.Path = result;
        this.IsComplete = true;
    }

    private static List<Vector3>? FindDropPath(Vector3 from, Vector3 destination, out string failure)
    {
        failure = string.Empty;
        float drop = from.Y - destination.Y;
        Vector3 horizontal = destination - from;
        horizontal.Y = 0;
        float distance = horizontal.Length();
        // 落差终点可能在较远处（例如奇坦那神影洞老二后的长滑道，落差约 30m、水平 12~19m）：
        // 水平距离放宽到 32m；是否真的能落下去仍由下面的走廊净空 + 落点地面检查判断。
        if (drop < 3f || drop > 64f || distance < 0.5f || distance > 32f)
        {
            failure = $"out of range (drop={drop:F1}, horizontal={distance:F1})";
            return null;
        }

        Vector3 direction = horizontal / distance;
        Vector3 side = new(-direction.Z, 0, direction.X);
        Vector3? landing = null;
        for (int lane = -1; lane <= 1; lane++)
        {
            Vector3 lateral = side * (lane * 0.35f);
            Vector3 approach = from + lateral + Vector3.UnitY;
            if (BGCollisionModule.RaycastMaterialFilter(approach, direction, out _, distance))
            {
                failure = $"lane {lane}: horizontal corridor blocked";
                return null;
            }

            // 从上层向下检查整个落点，排除中间楼板；不能仅检查目标高度附近的地面。
            Vector3 above = destination + lateral;
            above.Y = from.Y + 0.75f;
            if (!BGCollisionModule.RaycastMaterialFilter(above, -Vector3.UnitY, out RaycastHit hit, drop + 2f))
            {
                failure = $"lane {lane}: no ground under destination";
                return null;
            }
            if (MathF.Abs(hit.Point.Y - destination.Y) > 1f)
            {
                failure = $"lane {lane}: landing at {hit.Point.Y:F2}, expected {destination.Y:F2}";
                return null;
            }
            Vector3 normal = Vector3.Cross(hit.V2 - hit.V1, hit.V3 - hit.V1);
            if (normal.LengthSquared() < 0.0001f || MathF.Abs(Vector3.Normalize(normal).Y) < 0.6f)
            {
                failure = $"lane {lane}: landing too steep";
                return null;
            }
            if (lane == 0)
                landing = hit.Point;
        }

        return landing is { } point ? [point] : null;
    }

    /// <summary>
    /// 严格的落点检查（走廊净空、落点坡度）都失败后，如果目标确实在下方且落点附近有地面，
    /// 仍给出一条直接下落路径（等价于路径数据里的 MoveTo args=false，例如奇坦那神影洞的长滑道）。
    /// </summary>
    private bool TryFallbackDrop(out Vector3 landing, out string failure)
    {
        landing = default;
        failure = string.Empty;
        float drop = this.start.Y - this.destination.Y;
        Vector3 horizontal = this.destination - this.start;
        horizontal.Y = 0;
        float distance = horizontal.Length();
        if (drop < 3f || drop > 64f || distance < 0.5f || distance > 32f)
        {
            failure = $"out of range (drop={drop:F1}, horizontal={distance:F1})";
            return false;
        }

        Vector3 above = this.destination;
        above.Y = this.start.Y + 0.75f;
        if (!BGCollisionModule.RaycastMaterialFilter(above, -Vector3.UnitY, out RaycastHit hit, drop + 2f))
        {
            failure = "no ground under destination";
            return false;
        }

        // 落点可以在斜坡上（顺着滑下去），但必须确实在目标高度附近。
        if (MathF.Abs(hit.Point.Y - this.destination.Y) > 2f)
        {
            failure = $"landing at {hit.Point.Y:F2}, expected {this.destination.Y:F2}";
            return false;
        }

        landing = hit.Point;
        return true;
    }

    private bool TryConnect(Vector3 from, Vector3 target, out Vector3 end)
    {
        end = from;
        Vector3 offset = target - from;
        offset.Y = 0;
        float distance = offset.Length();
        if (distance < 0.01f)
            return false;
        Vector3 direction = offset / distance;
        Vector3 side = new(-direction.Z, 0, direction.X);
        int steps = (int)MathF.Ceiling(distance / 0.5f);
        for (int step = 1; step <= steps; step++)
        {
            Vector3 point = from + offset * ((float)step / steps);
            point.Y = end.Y;
            if (GetGround(point) is not { } ground)
            {
                this.FailureReason = $"No walkable ground near {point}";
                return false;
            }
            float rise = ground.Y - end.Y;
            if (rise > 0.5f || rise < -0.75f)
            {
                this.FailureReason = $"Ground height discontinuity at {ground}";
                return false;
            }

            // 两侧贴地与胸口射线排除窄边、悬空和墙体，不能仅凭目标点有地面就直走。
            for (int lane = -1; lane <= 1; lane++)
            {
                Vector3 lateral = side * (lane * 0.35f);
                if (GetGround(ground + lateral) is not { } edge || MathF.Abs(edge.Y - ground.Y) > 0.5f)
                {
                    this.FailureReason = $"Insufficient ground width at {ground}";
                    return false;
                }
                Vector3 segmentStart = end + lateral + Vector3.UnitY;
                Vector3 segment = ground + lateral + Vector3.UnitY - segmentStart;
                float length = segment.Length();
                if (length > 0.001f && BGCollisionModule.RaycastMaterialFilter(segmentStart, segment / length, out _, length))
                {
                    this.FailureReason = $"Obstacle between {end} and {ground}";
                    return false;
                }
                if (BGCollisionModule.RaycastMaterialFilter(edge + Vector3.UnitY * 0.5f,
                                                             Vector3.UnitY, out _, 1.8f))
                {
                    this.FailureReason = $"Insufficient headroom at {edge}";
                    return false;
                }
            }
            end = ground;
        }
        return true;
    }

    private static Vector3? GetGround(Vector3 point, float maxDistance = 1.75f)
    {
        if (BGCollisionModule.RaycastMaterialFilter(point + Vector3.UnitY * 0.75f, -Vector3.UnitY,
                                                     out RaycastHit hit, maxDistance))
        {
            Vector3 normal = Vector3.Cross(hit.V2 - hit.V1, hit.V3 - hit.V1);
            if (normal.LengthSquared() > 0.0001f && MathF.Abs(Vector3.Normalize(normal).Y) >= 0.6f)
                return hit.Point;
        }

        return null;
    }
}
