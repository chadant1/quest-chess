using System;
using System.Collections.Generic;
using System.Text;

namespace QuestChess.Core
{
    /// <summary>Piece kinds. On the board, white pieces are positive and black pieces negative.</summary>
    public static class Piece
    {
        public const int None = 0, Pawn = 1, Knight = 2, Bishop = 3, Rook = 4, Queen = 5, King = 6;
        public static int Kind(int p) { return p < 0 ? -p : p; }
        public static bool IsWhite(int p) { return p > 0; }
    }

    [Flags]
    public enum MoveFlags : byte { None = 0, Capture = 1, EnPassant = 2, Castle = 4, DoublePush = 8 }

    public struct Move : IEquatable<Move>
    {
        public byte From, To, Promotion;
        public MoveFlags Flags;

        public Move(int from, int to, MoveFlags flags, int promotion)
        {
            From = (byte)from; To = (byte)to; Flags = flags; Promotion = (byte)promotion;
        }

        public bool IsCapture { get { return (Flags & MoveFlags.Capture) != 0; } }
        public bool IsEnPassant { get { return (Flags & MoveFlags.EnPassant) != 0; } }
        public bool IsCastle { get { return (Flags & MoveFlags.Castle) != 0; } }
        public bool IsNull { get { return From == To; } }

        /// <summary>Square the captured piece stands on. Differs from To only for en passant.</summary>
        public int CaptureSquare { get { return IsEnPassant ? (From & 56) | (To & 7) : To; } }

        public bool Equals(Move o) { return From == o.From && To == o.To && Promotion == o.Promotion; }
        public override bool Equals(object o) { return o is Move && Equals((Move)o); }
        public override int GetHashCode() { return From | (To << 6) | (Promotion << 12); }

        public string ToUci()
        {
            string s = Board.SquareName(From) + Board.SquareName(To);
            return Promotion == 0 ? s : s + " pnbrqk"[Promotion];
        }
    }

    /// <summary>Position plus legal move generation. Square 0 is a1, 7 is h1, 63 is h8.</summary>
    public sealed class Board
    {
        public const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
        public const int MaxMoves = 256;

        public readonly int[] Sq = new int[64];
        public bool WhiteToMove = true;
        public int Castling;          // 1 = K, 2 = Q, 4 = k, 8 = q
        public int EpSquare = -1;
        public int HalfMove;
        public int FullMove = 1;
        public ulong Hash;
        public int WhiteKing = -1, BlackKing = -1;

        struct Undo
        {
            public Move Move; public int Moved, Captured, Castling, Ep, Half; public ulong Hash;
        }

        readonly List<Undo> undo = new List<Undo>(256);
        public int PlyCount { get { return undo.Count; } }

        static readonly int[][] KnightTargets = new int[64][];
        static readonly int[][] KingTargets = new int[64][];
        static readonly int[][][] Rays = new int[64][][]; // directions 0-3 straight, 4-7 diagonal
        static readonly int[] CastleMask = new int[64];
        static readonly ulong[][] ZPiece = new ulong[13][];
        static readonly ulong[] ZCastle = new ulong[16];
        static readonly ulong[] ZEp = new ulong[8];
        static readonly ulong ZSide;

        static Board()
        {
            int[] kf = { 1, 2, 2, 1, -1, -2, -2, -1 }, kr = { 2, 1, -1, -2, -2, -1, 1, 2 };
            int[] df = { 1, -1, 0, 0, 1, 1, -1, -1 }, dr = { 0, 0, 1, -1, 1, -1, 1, -1 };
            for (int s = 0; s < 64; s++)
            {
                int f = s & 7, r = s >> 3;
                List<int> n = new List<int>(), k = new List<int>();
                Rays[s] = new int[8][];
                for (int d = 0; d < 8; d++)
                {
                    if (OnBoard(f + kf[d], r + kr[d])) n.Add((r + kr[d]) * 8 + f + kf[d]);
                    if (OnBoard(f + df[d], r + dr[d])) k.Add((r + dr[d]) * 8 + f + df[d]);
                    List<int> ray = new List<int>();
                    for (int i = 1; OnBoard(f + df[d] * i, r + dr[d] * i); i++)
                        ray.Add((r + dr[d] * i) * 8 + f + df[d] * i);
                    Rays[s][d] = ray.ToArray();
                }
                KnightTargets[s] = n.ToArray();
                KingTargets[s] = k.ToArray();
                CastleMask[s] = 15;
            }
            CastleMask[4] = 15 & ~3; CastleMask[7] = 15 & ~1; CastleMask[0] = 15 & ~2;
            CastleMask[60] = 15 & ~12; CastleMask[63] = 15 & ~4; CastleMask[56] = 15 & ~8;

            ulong seed = 0x9E3779B97F4A7C15UL;
            for (int p = 0; p < 13; p++)
            {
                ZPiece[p] = new ulong[64];
                for (int s = 0; s < 64; s++) ZPiece[p][s] = NextKey(ref seed);
            }
            for (int i = 0; i < 16; i++) ZCastle[i] = NextKey(ref seed);
            for (int i = 0; i < 8; i++) ZEp[i] = NextKey(ref seed);
            ZSide = NextKey(ref seed);
        }

        static ulong NextKey(ref ulong s)
        {
            unchecked
            {
                s += 0x9E3779B97F4A7C15UL;
                ulong z = s;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        static bool OnBoard(int f, int r) { return f >= 0 && f < 8 && r >= 0 && r < 8; }

        public static string SquareName(int s) { return "" + (char)('a' + (s & 7)) + (char)('1' + (s >> 3)); }
        public static int ParseSquare(string s) { return (s[0] - 'a') + (s[1] - '1') * 8; }

        public Board() : this(StartFen) { }

        public Board(string fen)
        {
            string[] parts = fen.Trim().Split(' ');
            int f = 0, r = 7;
            foreach (char c in parts[0])
            {
                if (c == '/') { r--; f = 0; }
                else if (char.IsDigit(c)) f += c - '0';
                else
                {
                    int kind = " PNBRQK".IndexOf(char.ToUpperInvariant(c));
                    if (kind < 1 || !OnBoard(f, r)) throw new ArgumentException("Bad FEN: " + fen);
                    int s = r * 8 + f;
                    Sq[s] = char.IsUpper(c) ? kind : -kind;
                    if (kind == Piece.King) { if (Sq[s] > 0) WhiteKing = s; else BlackKing = s; }
                    f++;
                }
            }
            WhiteToMove = parts.Length < 2 || parts[1] == "w";
            if (parts.Length > 2)
                foreach (char c in parts[2]) { int i = "KQkq".IndexOf(c); if (i >= 0) Castling |= 1 << i; }
            if (parts.Length > 3 && parts[3] != "-") EpSquare = ParseSquare(parts[3]);
            if (parts.Length > 4) HalfMove = int.Parse(parts[4]);
            if (parts.Length > 5) FullMove = int.Parse(parts[5]);
            if (EpSquare >= 0 && !EpCapturable(EpSquare, WhiteToMove)) EpSquare = -1;
            Hash = ComputeHash();
        }

        public Board Clone()
        {
            Board b = new Board("8/8/8/8/8/8/8/8 w - - 0 1");
            Array.Copy(Sq, b.Sq, 64);
            b.WhiteToMove = WhiteToMove; b.Castling = Castling; b.EpSquare = EpSquare;
            b.HalfMove = HalfMove; b.FullMove = FullMove; b.Hash = Hash;
            b.WhiteKing = WhiteKing; b.BlackKing = BlackKing;
            b.undo.AddRange(undo);
            return b;
        }

        public ulong ComputeHash()
        {
            ulong h = ZCastle[Castling];
            for (int s = 0; s < 64; s++) if (Sq[s] != 0) h ^= ZPiece[Sq[s] + 6][s];
            if (EpSquare >= 0) h ^= ZEp[EpSquare & 7];
            if (!WhiteToMove) h ^= ZSide;
            return h;
        }

        public string ToFen()
        {
            StringBuilder sb = new StringBuilder();
            for (int r = 7; r >= 0; r--)
            {
                int empty = 0;
                for (int f = 0; f < 8; f++)
                {
                    int p = Sq[r * 8 + f];
                    if (p == 0) { empty++; continue; }
                    if (empty > 0) { sb.Append(empty); empty = 0; }
                    char c = " PNBRQK"[Piece.Kind(p)];
                    sb.Append(p > 0 ? c : char.ToLowerInvariant(c));
                }
                if (empty > 0) sb.Append(empty);
                if (r > 0) sb.Append('/');
            }
            sb.Append(WhiteToMove ? " w " : " b ");
            if (Castling == 0) sb.Append('-');
            else for (int i = 0; i < 4; i++) if ((Castling & (1 << i)) != 0) sb.Append("KQkq"[i]);
            sb.Append(' ').Append(EpSquare < 0 ? "-" : SquareName(EpSquare));
            sb.Append(' ').Append(HalfMove).Append(' ').Append(FullMove);
            return sb.ToString();
        }

        /// <summary>True when a pawn of the side to move stands ready to capture on the ep square.</summary>
        bool EpCapturable(int ep, bool white)
        {
            int f = ep & 7, r = white ? (ep >> 3) - 1 : (ep >> 3) + 1, pawn = white ? 1 : -1;
            return (f > 0 && Sq[r * 8 + f - 1] == pawn) || (f < 7 && Sq[r * 8 + f + 1] == pawn);
        }

        public bool IsAttacked(int s, bool byWhite)
        {
            int sign = byWhite ? 1 : -1, f = s & 7, r = s >> 3;
            int pr = r - sign;
            if (pr >= 0 && pr < 8)
            {
                if (f > 0 && Sq[pr * 8 + f - 1] == sign) return true;
                if (f < 7 && Sq[pr * 8 + f + 1] == sign) return true;
            }
            int[] t = KnightTargets[s];
            for (int i = 0; i < t.Length; i++) if (Sq[t[i]] == sign * Piece.Knight) return true;
            t = KingTargets[s];
            for (int i = 0; i < t.Length; i++) if (Sq[t[i]] == sign * Piece.King) return true;
            int[][] rays = Rays[s];
            for (int d = 0; d < 8; d++)
            {
                int[] ray = rays[d];
                for (int i = 0; i < ray.Length; i++)
                {
                    int p = Sq[ray[i]];
                    if (p == 0) continue;
                    p *= sign;
                    if (p == Piece.Queen || p == (d < 4 ? Piece.Rook : Piece.Bishop)) return true;
                    break;
                }
            }
            return false;
        }

        public bool InCheck(bool white)
        {
            int k = white ? WhiteKing : BlackKing;
            return k >= 0 && IsAttacked(k, !white);
        }
        public bool InCheck() { return InCheck(WhiteToMove); }

        static void AddPawn(Move[] buf, ref int n, int from, int to, MoveFlags flags)
        {
            int r = to >> 3;
            if (r == 0 || r == 7)
            {
                buf[n++] = new Move(from, to, flags, Piece.Queen);
                buf[n++] = new Move(from, to, flags, Piece.Knight);
                buf[n++] = new Move(from, to, flags, Piece.Rook);
                buf[n++] = new Move(from, to, flags, Piece.Bishop);
            }
            else buf[n++] = new Move(from, to, flags, 0);
        }

        /// <summary>Moves that obey piece movement but may leave the mover's king in check.</summary>
        public int GeneratePseudo(Move[] buf, bool tacticalOnly)
        {
            int n = 0, sign = WhiteToMove ? 1 : -1;
            for (int s = 0; s < 64; s++)
            {
                int p = Sq[s] * sign;
                if (p <= 0) continue;
                int f = s & 7, r = s >> 3;
                if (p == Piece.Pawn)
                {
                    int one = s + 8 * sign;
                    bool promoting = (one >> 3) == (WhiteToMove ? 7 : 0);
                    if (Sq[one] == 0 && (!tacticalOnly || promoting))
                    {
                        AddPawn(buf, ref n, s, one, MoveFlags.None);
                        if (r == (WhiteToMove ? 1 : 6) && Sq[one + 8 * sign] == 0)
                            buf[n++] = new Move(s, one + 8 * sign, MoveFlags.DoublePush, 0);
                    }
                    for (int df = -1; df <= 1; df += 2)
                    {
                        if (f + df < 0 || f + df > 7) continue;
                        int to = one + df;
                        if (Sq[to] * sign < 0) AddPawn(buf, ref n, s, to, MoveFlags.Capture);
                        else if (to == EpSquare)
                            buf[n++] = new Move(s, to, MoveFlags.Capture | MoveFlags.EnPassant, 0);
                    }
                }
                else if (p == Piece.Knight || p == Piece.King)
                {
                    int[] t = p == Piece.Knight ? KnightTargets[s] : KingTargets[s];
                    for (int i = 0; i < t.Length; i++)
                    {
                        int q = Sq[t[i]] * sign;
                        if (q < 0) buf[n++] = new Move(s, t[i], MoveFlags.Capture, 0);
                        else if (q == 0 && !tacticalOnly) buf[n++] = new Move(s, t[i], MoveFlags.None, 0);
                    }
                    if (p == Piece.King && !tacticalOnly) n = AddCastles(buf, n, s);
                }
                else
                {
                    int d0 = p == Piece.Bishop ? 4 : 0, d1 = p == Piece.Rook ? 4 : 8;
                    for (int d = d0; d < d1; d++)
                    {
                        int[] ray = Rays[s][d];
                        for (int i = 0; i < ray.Length; i++)
                        {
                            int q = Sq[ray[i]] * sign;
                            if (q == 0) { if (!tacticalOnly) buf[n++] = new Move(s, ray[i], MoveFlags.None, 0); continue; }
                            if (q < 0) buf[n++] = new Move(s, ray[i], MoveFlags.Capture, 0);
                            break;
                        }
                    }
                }
            }
            return n;
        }

        int AddCastles(Move[] buf, int n, int king)
        {
            int home = WhiteToMove ? 4 : 60, sign = WhiteToMove ? 1 : -1;
            int rights = WhiteToMove ? Castling & 3 : Castling >> 2;
            if (king != home || rights == 0 || IsAttacked(home, !WhiteToMove)) return n;
            if ((rights & 1) != 0 && Sq[home + 3] == sign * Piece.Rook && Sq[home + 1] == 0 && Sq[home + 2] == 0
                && !IsAttacked(home + 1, !WhiteToMove) && !IsAttacked(home + 2, !WhiteToMove))
                buf[n++] = new Move(home, home + 2, MoveFlags.Castle, 0);
            if ((rights & 2) != 0 && Sq[home - 4] == sign * Piece.Rook && Sq[home - 1] == 0 && Sq[home - 2] == 0
                && Sq[home - 3] == 0 && !IsAttacked(home - 1, !WhiteToMove) && !IsAttacked(home - 2, !WhiteToMove))
                buf[n++] = new Move(home, home - 2, MoveFlags.Castle, 0);
            return n;
        }

        void Put(int s, int p) { Sq[s] = p; Hash ^= ZPiece[p + 6][s]; }
        void Lift(int s) { Hash ^= ZPiece[Sq[s] + 6][s]; Sq[s] = 0; }

        public void Make(Move m)
        {
            int moved = Sq[m.From], sign = moved > 0 ? 1 : -1;
            Undo u = new Undo();
            u.Move = m; u.Moved = moved; u.Castling = Castling; u.Ep = EpSquare; u.Half = HalfMove; u.Hash = Hash;
            if (m.IsCapture) { u.Captured = Sq[m.CaptureSquare]; Lift(m.CaptureSquare); }
            undo.Add(u);

            if (EpSquare >= 0) Hash ^= ZEp[EpSquare & 7];
            EpSquare = -1;
            Lift(m.From);
            Put(m.To, m.Promotion != 0 ? sign * m.Promotion : moved);

            if (moved == Piece.King) WhiteKing = m.To; else if (moved == -Piece.King) BlackKing = m.To;
            if (m.IsCastle)
            {
                bool kingSide = m.To > m.From;
                int rookFrom = kingSide ? m.From + 3 : m.From - 4, rookTo = kingSide ? m.From + 1 : m.From - 1;
                Lift(rookFrom);
                Put(rookTo, sign * Piece.Rook);
            }

            Hash ^= ZCastle[Castling];
            Castling &= CastleMask[m.From] & CastleMask[m.To];
            Hash ^= ZCastle[Castling];

            HalfMove = Piece.Kind(moved) == Piece.Pawn || m.IsCapture ? 0 : HalfMove + 1;
            if (!WhiteToMove) FullMove++;
            WhiteToMove = !WhiteToMove;
            Hash ^= ZSide;

            if ((m.Flags & MoveFlags.DoublePush) != 0)
            {
                int ep = (m.From + m.To) / 2;
                if (EpCapturable(ep, WhiteToMove)) { EpSquare = ep; Hash ^= ZEp[ep & 7]; }
            }
        }

        public void Unmake()
        {
            Undo u = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            Move m = u.Move;
            int sign = u.Moved > 0 ? 1 : -1;
            Sq[m.To] = 0;
            Sq[m.From] = u.Moved;
            if (m.IsCapture) Sq[m.CaptureSquare] = u.Captured;
            if (m.IsCastle)
            {
                bool kingSide = m.To > m.From;
                Sq[kingSide ? m.From + 1 : m.From - 1] = 0;
                Sq[kingSide ? m.From + 3 : m.From - 4] = sign * Piece.Rook;
            }
            if (u.Moved == Piece.King) WhiteKing = m.From; else if (u.Moved == -Piece.King) BlackKing = m.From;
            WhiteToMove = !WhiteToMove;
            if (!WhiteToMove) FullMove--;
            Castling = u.Castling; EpSquare = u.Ep; HalfMove = u.Half; Hash = u.Hash;
        }

        public List<Move> LegalMoves()
        {
            Move[] buf = new Move[MaxMoves];
            int n = GeneratePseudo(buf, false);
            List<Move> legal = new List<Move>(n);
            for (int i = 0; i < n; i++) if (IsLegal(buf[i])) legal.Add(buf[i]);
            return legal;
        }

        /// <summary>For a pseudo-legal move: does it keep the mover's own king safe?</summary>
        public bool IsLegal(Move m)
        {
            bool white = WhiteToMove;
            Make(m);
            bool ok = !InCheck(white);
            Unmake();
            return ok;
        }

        /// <summary>How many earlier positions (since the last irreversible move) match this one.</summary>
        public int CountEarlierRepeats()
        {
            int count = 0;
            for (int i = undo.Count - 2, back = 2; i >= 0 && back <= HalfMove; i -= 2, back += 2)
                if (undo[i].Hash == Hash) count++;
            return count;
        }

        /// <summary>Repetition key: an ep square counts only when the ep capture is really legal.</summary>
        public ulong PositionKey()
        {
            if (EpSquare < 0) return Hash;
            foreach (Move m in LegalMoves()) if (m.IsEnPassant) return Hash;
            return Hash ^ ZEp[EpSquare & 7];
        }

        /// <summary>Dead positions by material: K v K, K+minor v K, or only same-coloured bishops.</summary>
        public bool InsufficientMaterial()
        {
            int knights = 0, lightBishops = 0, darkBishops = 0;
            for (int s = 0; s < 64; s++)
            {
                switch (Piece.Kind(Sq[s]))
                {
                    case Piece.Pawn: case Piece.Rook: case Piece.Queen: return false;
                    case Piece.Knight: knights++; break;
                    case Piece.Bishop: if ((((s & 7) + (s >> 3)) & 1) == 0) darkBishops++; else lightBishops++; break;
                }
            }
            if (knights == 0) return lightBishops == 0 || darkBishops == 0;
            return knights == 1 && lightBishops + darkBishops == 0;
        }

        public long Perft(int depth)
        {
            Move[] buf = new Move[MaxMoves];
            int n = GeneratePseudo(buf, false);
            long total = 0;
            for (int i = 0; i < n; i++)
            {
                bool white = WhiteToMove;
                Make(buf[i]);
                if (!InCheck(white)) total += depth <= 1 ? 1 : Perft(depth - 1);
                Unmake();
            }
            return total;
        }
    }
}
