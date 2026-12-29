using System;
using System.Collections.Generic;

namespace QuestChess.Core
{
    public enum GameState
    {
        Playing, Checkmate, Stalemate, InsufficientMaterial, FivefoldRepetition, SeventyFiveMoves, DrawClaimed, Resigned
    }

    /// <summary>A full game: move list, notation, undo and every way a game can end.</summary>
    public sealed class ChessGame
    {
        public Board Board { get; private set; }
        public GameState State { get; private set; }
        /// <summary>1 = white won, -1 = black won, 0 = drawn or still playing.</summary>
        public int Winner { get; private set; }
        public List<Move> Moves { get; private set; }
        public List<string> Notation { get; private set; }

        readonly List<ulong> keys = new List<ulong>();
        List<Move> legal;

        public ChessGame() : this(Board.StartFen) { }

        public ChessGame(string fen)
        {
            Board = new Board(fen);
            Moves = new List<Move>();
            Notation = new List<string>();
            keys.Add(Board.PositionKey());
            Refresh();
        }

        public bool IsOver { get { return State != GameState.Playing; } }
        public bool InCheck { get { return Board.InCheck(); } }
        public IList<Move> LegalMoves { get { return legal; } }

        public List<Move> LegalMovesFrom(int square)
        {
            List<Move> r = new List<Move>();
            if (!IsOver) foreach (Move m in legal) if (m.From == square) r.Add(m);
            return r;
        }

        /// <summary>Finds the legal move matching a drop. Promotion is ignored for ordinary moves.</summary>
        public bool TryFind(int from, int to, int promotion, out Move move)
        {
            if (!IsOver)
                foreach (Move m in legal)
                    if (m.From == from && m.To == to && (m.Promotion == 0 || m.Promotion == promotion)) { move = m; return true; }
            move = new Move();
            return false;
        }

        public bool Play(Move requested)
        {
            if (IsOver) return false;
            int i = legal.IndexOf(requested);
            if (i < 0) return false;
            Move m = legal[i];
            string san = SanBody(m);
            Board.Make(m);
            Moves.Add(m);
            keys.Add(Board.PositionKey());
            Refresh();
            Notation.Add(san + (State == GameState.Checkmate ? "#" : Board.InCheck() ? "+" : ""));
            return true;
        }

        public bool UndoLast()
        {
            if (Moves.Count == 0) return false;
            Board.Unmake();
            Moves.RemoveAt(Moves.Count - 1);
            Notation.RemoveAt(Notation.Count - 1);
            keys.RemoveAt(keys.Count - 1);
            Refresh();
            return true;
        }

        public int Repetitions
        {
            get
            {
                int n = 0;
                ulong now = keys[keys.Count - 1];
                foreach (ulong k in keys) if (k == now) n++;
                return n;
            }
        }

        /// <summary>Threefold repetition and the fifty-move rule must be claimed by a player.</summary>
        public bool CanClaimDraw { get { return !IsOver && (Repetitions >= 3 || Board.HalfMove >= 100); } }

        public bool ClaimDraw()
        {
            if (!CanClaimDraw) return false;
            State = GameState.DrawClaimed;
            return true;
        }

        public void Resign(bool white)
        {
            if (IsOver) return;
            State = GameState.Resigned;
            Winner = white ? -1 : 1;
        }

        void Refresh()
        {
            legal = Board.LegalMoves();
            Winner = 0;
            if (legal.Count == 0)
            {
                State = Board.InCheck() ? GameState.Checkmate : GameState.Stalemate;
                if (State == GameState.Checkmate) Winner = Board.WhiteToMove ? -1 : 1;
            }
            else if (Board.InsufficientMaterial()) State = GameState.InsufficientMaterial;
            else if (Repetitions >= 5) State = GameState.FivefoldRepetition;
            else if (Board.HalfMove >= 150) State = GameState.SeventyFiveMoves;
            else State = GameState.Playing;
        }

        string SanBody(Move m)
        {
            if (m.IsCastle) return m.To > m.From ? "O-O" : "O-O-O";
            int kind = Piece.Kind(Board.Sq[m.From]);
            string s = "";
            if (kind == Piece.Pawn) { if (m.IsCapture) s = "" + (char)('a' + (m.From & 7)); }
            else
            {
                s = "" + " PNBRQK"[kind];
                bool others = false, sameFile = false, sameRank = false;
                foreach (Move o in legal)
                {
                    if (o.To != m.To || o.From == m.From || Board.Sq[o.From] != Board.Sq[m.From]) continue;
                    others = true;
                    if ((o.From & 7) == (m.From & 7)) sameFile = true;
                    if ((o.From >> 3) == (m.From >> 3)) sameRank = true;
                }
                if (others)
                {
                    if (!sameFile) s += (char)('a' + (m.From & 7));
                    else if (!sameRank) s += (char)('1' + (m.From >> 3));
                    else s += Board.SquareName(m.From);
                }
            }
            if (m.IsCapture) s += "x";
            s += Board.SquareName(m.To);
            if (m.Promotion != 0) s += "=" + " PNBRQK"[m.Promotion];
            return s;
        }
    }
}
