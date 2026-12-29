using System;
using UnityEngine;

namespace QuestChess
{
    /// <summary>
    /// Where the player can walk in one world, and how high the ground is there. The editor script WalkBaker works this out
    /// from the scenery, so the headset needs no physics for it. Each cell is 15 bits of height and one bit for "can stand here".
    /// </summary>
    public sealed class WalkMap
    {
        public const int N = 352;
        public const float Cell = 0.25f, Half = N * Cell / 2;
        const float Low = -32, Span = 64;

        readonly ushort[] cells = new ushort[N * N];

        public WalkMap(byte[] data)
        {
            if (data.Length != N * N * 2) throw new ArgumentException("Walk map has the wrong size: " + data.Length);
            Buffer.BlockCopy(data, 0, cells, 0, data.Length);
        }

        public static ushort Pack(float height, bool walkable)
        {
            return (ushort)(Mathf.RoundToInt(Mathf.Clamp01((height - Low) / Span) * 32767) | (walkable ? 0x8000 : 0));
        }

        public bool Walkable(Vector3 p)
        {
            int x = Mathf.FloorToInt((p.x + Half) / Cell), z = Mathf.FloorToInt((p.z + Half) / Cell);
            return x >= 0 && z >= 0 && x < N && z < N && (cells[z * N + x] & 0x8000) != 0;
        }

        float At(int x, int z)
        {
            return (cells[Mathf.Clamp(z, 0, N - 1) * N + Mathf.Clamp(x, 0, N - 1)] & 0x7fff) / 32767f * Span + Low;
        }

        public float Height(Vector3 p)
        {
            float fx = (p.x + Half) / Cell - 0.5f, fz = (p.z + Half) / Cell - 0.5f;
            int x = Mathf.FloorToInt(fx), z = Mathf.FloorToInt(fz);
            fx -= x; fz -= z;
            return Mathf.Lerp(Mathf.Lerp(At(x, z), At(x + 1, z), fx), Mathf.Lerp(At(x, z + 1), At(x + 1, z + 1), fx), fz);
        }
    }
}
