using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace QuestChess.Core
{
    public enum Difficulty { Beginner, Casual, Strong, Master }

    /// <summary>
    /// Offline opponent. Think() is meant to run on a background thread so the headset never drops frames;
    /// call Cancel() from the main thread to stop it early.
    /// </summary>
    public sealed class ChessAI
    {
        const int Mate = 30000, Infinity = 32000, MaxPly = 64, TableSize = 1 << 18;

        static readonly int[] Value = { 0, 100, 320, 330, 500, 900, 0 };

        // Piece-square tables, written with rank 8 on the first line.
        static readonly int[][] Tables =
        {
            null,
            new[] { 0,0,0,0,0,0,0,0, 50,50,50,50,50,50,50,50, 10,10,20,30,30,20,10,10, 5,5,10,25,25,10,5,5,
                    0,0,0,20,20,0,0,0, 5,-5,-10,0,0,-10,-5,5, 5,10,10,-20,-20,10,10,5, 0,0,0,0,0,0,0,0 },
            new[] { -50,-40,-30,-30,-30,-30,-40,-50, -40,-20,0,0,0,0,-20,-40, -30,0,10,15,15,10,0,-30, -30,5,15,20,20,15,5,-30,
                    -30,0,15,20,20,15,0,-30, -30,5,10,15,15,10,5,-30, -40,-20,0,5,5,0,-20,-40, -50,-40,-30,-30,-30,-30,-40,-50 },
            new[] { -20,-10,-10,-10,-10,-10,-10,-20, -10,0,0,0,0,0,0,-10, -10,0,5,10,10,5,0,-10, -10,5,5,10,10,5,5,-10,
                    -10,0,10,10,10,10,0,-10, -10,10,10,10,10,10,10,-10, -10,5,0,0,0,0,5,-10, -20,-10,-10,-10,-10,-10,-10,-20 },
            new[] { 0,0,0,0,0,0,0,0, 5,10,10,10,10,10,10,5, -5,0,0,0,0,0,0,-5, -5,0,0,0,0,0,0,-5,
                    -5,0,0,0,0,0,0,-5, -5,0,0,0,0,0,0,-5, -5,0,0,0,0,0,0,-5, 0,0,0,5,5,0,0,0 },
            new[] { -20,-10,-10,-5,-5,-10,-10,-20, -10,0,0,0,0,0,0,-10, -10,0,5,5,5,5,0,-10, -5,0,5,5,5,5,0,-5,
                    0,0,5,5,5,5,0,-5, -10,5,5,5,5,5,0,-10, -10,0,5,0,0,0,0,-10, -20,-10,-10,-5,-5,-10,-10,-20 },
            new[] { -30,-40,-40,-50,-50,-40,-40,-30, -30,-40,-40,-50,-50,-40,-40,-30, -30,-40,-40,-50,-50,-40,-40,-30, -30,-40,-40,-50,-50,-40,-40,-30,
                    -20,-30,-30,-40,-40,-30,-30,-20, -10,-20,-20,-20,-20,-20,-20,-10, 20,20,0,0,0,0,20,20, 20,30,10,0,0,10,30,20 }
        };
        static readonly int[] KingEndgame =
        {
            -50,-40,-30,-20,-20,-30,-40,-50, -30,-20,-10,0,0,-10,-20,-30, -30,-10,20,30,30,20,-10,-30, -30,-10,30,40,40,30,-10,-30,
            -30,-10,30,40,40,30,-10,-30, -30,-10,20,30,30,20,-10,-30, -30,-30,0,0,0,0,-30,-30, -50,-30,-30,-30,-30,-30,-30,-50
        };

        struct Entry { public ulong Key; public Move Best; public short Score; public sbyte Depth; public byte Bound; }

        readonly Entry[] table = new Entry[TableSize];
        readonly Move[][] buffers = new Move[MaxPly + 1][];
        readonly int[][] scores = new int[MaxPly + 1][];
        readonly Move[] killers = new Move[MaxPly + 1];
        readonly int[] history = new int[64 * 64];
        readonly Random random;
        readonly Stopwatch clock = new Stopwatch();

        Board board;
        long limitMs;
        bool stopped;
        volatile bool cancelled;

        public int LastDepth { get; private set; }
        public long LastNodes { get; private set; }

        public ChessAI() : this(Environment.TickCount) { }
        public ChessAI(int seed)
        {
            random = new Random(seed);
            for (int i = 0; i <= MaxPly; i++) { buffers[i] = new Move[Board.MaxMoves]; scores[i] = new int[Board.MaxMoves]; }
        }

        public void Cancel() { cancelled = true; }

        /// <summary>Picks a legal move. The position must not be finished. The caller's board is not modified.</summary>
        public Move Think(Board position, Difficulty level)
        {
            cancelled = false; stopped = false; LastNodes = 0; LastDepth = 0;
            board = position.Clone();
            Array.Clear(history, 0, history.Length);
            Array.Clear(killers, 0, killers.Length);
            List<Move> root = board.LegalMoves();
            if (root.Count == 0) throw new InvalidOperationException("No legal moves");
            if (root.Count == 1) return root[0];

            clock.Reset(); clock.Start();
            switch (level)
            {
                case Difficulty.Beginner: limitMs = 1500; return PickLoosely(root, 0, 140);
                case Difficulty.Casual: limitMs = 2500; return PickLoosely(root, 2, 35);
                case Difficulty.Strong: limitMs = 1500; return Deepen(root, 5);
                default: limitMs = 4000; return Deepen(root, 30);
            }
        }

        /// <summary>Scores every move, then adds human-like wobble so weaker levels make natural mistakes.</summary>
        Move PickLoosely(List<Move> root, int depth, int wobble)
        {
            Move best = root[0];
            int bestScore = -Infinity * 2;
            foreach (Move m in root)
            {
                board.Make(m);
                int s = -Search(depth, -Infinity, Infinity, 1);
                board.Unmake();
                if (stopped) break;
                if (s < Mate - MaxPly) s += random.Next(wobble + 1);
                if (s > bestScore) { bestScore = s; best = m; }
            }
            LastDepth = depth + 1;
            return best;
        }

        Move Deepen(List<Move> root, int maxDepth)
        {
            // Shuffle first so equal openings vary from game to game.
            for (int i = root.Count - 1; i > 0; i--) { int j = random.Next(i + 1); Move t = root[i]; root[i] = root[j]; root[j] = t; }
            Move best = root[0];
            for (int depth = 1; depth <= maxDepth; depth++)
            {
                int alpha = -Infinity;
                Move depthBest = root[0];
                for (int i = 0; i < root.Count; i++)
                {
                    board.Make(root[i]);
                    int s = -Search(depth - 1, -Infinity, -alpha, 1);
                    board.Unmake();
                    if (stopped) break;
                    if (s > alpha) { alpha = s; depthBest = root[i]; }
                }
                if (stopped) { if (alpha > -Infinity) best = depthBest; break; }
                best = depthBest;
                LastDepth = depth;
                root.Remove(best); root.Insert(0, best);
                if (alpha > Mate - MaxPly || alpha < -Mate + MaxPly) break;
                if (clock.ElapsedMilliseconds > limitMs / 2) break;
            }
            return best;
        }

        bool OutOfTime()
        {
            if (!stopped && (LastNodes & 1023) == 0 && (cancelled || clock.ElapsedMilliseconds > limitMs)) stopped = true;
            return stopped;
        }

        int Search(int depth, int alpha, int beta, int ply)
        {
            LastNodes++;
            if (OutOfTime()) return 0;
            if (board.CountEarlierRepeats() > 0 || board.InsufficientMaterial()) return 0;
            bool check = board.InCheck();
            if (check) depth++;
            if (ply >= MaxPly) return Evaluate();
            if (depth <= 0) return Quiesce(alpha, beta, ply);

            int slot = (int)(board.Hash & (TableSize - 1));
            Entry e = table[slot];
            Move hashMove = new Move();
            if (e.Key == board.Hash)
            {
                hashMove = e.Best;
                if (e.Depth >= depth && board.HalfMove < 80)
                {
                    int s = e.Score;
                    if (s > Mate - MaxPly) s -= ply; else if (s < -Mate + MaxPly) s += ply;
                    if (e.Bound == 0 || (e.Bound == 1 && s >= beta) || (e.Bound == 2 && s <= alpha)) return s;
                }
            }

            Move[] buf = buffers[ply];
            int n = board.GeneratePseudo(buf, false);
            Score(buf, n, ply, hashMove);
            int original = alpha, best = -Infinity, legal = 0;
            Move bestMove = new Move();
            bool white = board.WhiteToMove;
            for (int i = 0; i < n; i++)
            {
                Pick(buf, scores[ply], i, n);
                Move m = buf[i];
                board.Make(m);
                if (board.InCheck(white)) { board.Unmake(); continue; }
                legal++;
                int s = -Search(depth - 1, -beta, -alpha, ply + 1);
                board.Unmake();
                if (stopped) return 0;
                if (s > best) { best = s; bestMove = m; }
                if (s > alpha) alpha = s;
                if (alpha >= beta)
                {
                    if (!m.IsCapture) { killers[ply] = m; history[m.From * 64 + m.To] += depth * depth; }
                    break;
                }
            }
            if (legal == 0) return check ? -Mate + ply : 0;
            if (board.HalfMove >= 100) return 0;

            int stored = best;
            if (stored > Mate - MaxPly) stored += ply; else if (stored < -Mate + MaxPly) stored -= ply;
            e.Key = board.Hash; e.Best = bestMove; e.Score = (short)stored; e.Depth = (sbyte)Math.Min(depth, 100);
            e.Bound = (byte)(best >= beta ? 1 : best <= original ? 2 : 0);
            table[slot] = e;
            return best;
        }

        int Quiesce(int alpha, int beta, int ply)
        {
            LastNodes++;
            if (OutOfTime()) return 0;
            int stand = Evaluate();
            if (stand >= beta || ply >= MaxPly) return stand;
            if (stand > alpha) alpha = stand;
            Move[] buf = buffers[ply];
            int n = board.GeneratePseudo(buf, true);
            Score(buf, n, ply, new Move());
            bool white = board.WhiteToMove;
            for (int i = 0; i < n; i++)
            {
                Pick(buf, scores[ply], i, n);
                board.Make(buf[i]);
                if (board.InCheck(white)) { board.Unmake(); continue; }
                int s = -Quiesce(-beta, -alpha, ply + 1);
                board.Unmake();
                if (stopped) return 0;
                if (s > stand) stand = s;
                if (s > alpha) alpha = s;
                if (alpha >= beta) break;
            }
            return stand;
        }

        void Score(Move[] buf, int n, int ply, Move hashMove)
        {
            int[] sc = scores[ply];
            for (int i = 0; i < n; i++)
            {
                Move m = buf[i];
                if (!hashMove.IsNull && m.Equals(hashMove)) sc[i] = int.MaxValue;
                else if (m.IsCapture)
                    sc[i] = 1000000000 + Value[Piece.Kind(board.Sq[m.CaptureSquare])] * 16 - Piece.Kind(board.Sq[m.From]) + Value[m.Promotion];
                else if (m.Promotion != 0) sc[i] = 900000000 + Value[m.Promotion];
                else if (m.Equals(killers[ply])) sc[i] = 800000000;
                else sc[i] = history[m.From * 64 + m.To];
            }
        }

        static void Pick(Move[] buf, int[] sc, int i, int n)
        {
            int b = i;
            for (int j = i + 1; j < n; j++) if (sc[j] > sc[b]) b = j;
            if (b == i) return;
            Move m = buf[i]; buf[i] = buf[b]; buf[b] = m;
            int s = sc[i]; sc[i] = sc[b]; sc[b] = s;
        }

        /// <summary>Static score in centipawns from the side to move's point of view.</summary>
        int Evaluate()
        {
            int score = 0, heavy = 0, bishopsW = 0, bishopsB = 0;
            for (int s = 0; s < 64; s++)
            {
                int p = board.Sq[s];
                if (p == 0) continue;
                int k = Piece.Kind(p);
                if (k == Piece.King) continue;
                if (k != Piece.Pawn) heavy += Value[k];
                if (k == Piece.Bishop) { if (p > 0) bishopsW++; else bishopsB++; }
                int v = Value[k] + Tables[k][p > 0 ? s ^ 56 : s];
                score += p > 0 ? v : -v;
            }
            if (bishopsW >= 2) score += 30;
            if (bishopsB >= 2) score -= 30;
            int[] king = heavy <= 2600 ? KingEndgame : Tables[Piece.King];
            score += king[board.WhiteKing ^ 56] - king[board.BlackKing];
            if (heavy <= 1400 && Math.Abs(score) > 300)
            {
                // Winning endgames: bring the kings together and push the loser to the edge.
                int loser = score > 0 ? board.BlackKing : board.WhiteKing, winner = score > 0 ? board.WhiteKing : board.BlackKing;
                int lf = loser & 7, lr = loser >> 3;
                int edge = Math.Max(3 - lf, lf - 4) + Math.Max(3 - lr, lr - 4);
                int apart = Math.Abs(lf - (winner & 7)) + Math.Abs(lr - (winner >> 3));
                int push = edge * 10 + (14 - apart) * 4;
                score += score > 0 ? push : -push;
            }
            return board.WhiteToMove ? score : -score;
        }
    }
}
