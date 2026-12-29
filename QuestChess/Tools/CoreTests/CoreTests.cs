using System;
using System.Collections.Generic;
using System.Diagnostics;
using QuestChess.Core;

/// <summary>Command-line checks for the chess rules and AI. Usage: CoreTests.exe perft1|perft2|perft3|perft4|rules|ai|selfplay</summary>
static class CoreTests
{
    static int failed, passed;

    static void Check(string name, bool ok, string detail)
    {
        if (ok) passed++; else failed++;
        if (!ok || detail != "") Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + name + (detail == "" ? "" : "  " + detail));
    }
    static void Check(string name, bool ok) { Check(name, ok, ""); }

    static int Main(string[] args)
    {
        Stopwatch w = Stopwatch.StartNew();
        switch (args[0])
        {
            // Published perft node counts (chessprogramming.org "Perft Results").
            case "perft1": Perft("start", Board.StartFen, new long[] { 20, 400, 8902, 197281, 4865609 }); break;
            case "perft2": Perft("kiwipete", "r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1", new long[] { 48, 2039, 97862, 4085603 }); break;
            case "perft3":
                Perft("position3", "8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1", new long[] { 14, 191, 2812, 43238, 674624 });
                Perft("position4", "r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1", new long[] { 6, 264, 9467, 422333 });
                break;
            case "perft4":
                Perft("position5", "rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8", new long[] { 44, 1486, 62379, 2103487 });
                Perft("position6", "r4rk1/1pp1qppp/p1np1n2/2b1p1B1/2B1P1b1/P1NP1N2/1PP1QPPP/R4RK1 w - - 0 10", new long[] { 46, 2079, 89890, 3894594 });
                break;
            case "rules": Rules(); break;
            case "ai": Ai(); break;
            case "selfplay": SelfPlay(args.Length > 1 ? int.Parse(args[1]) : 0, args.Length > 1 ? 1 : 4); break;
            default: Console.WriteLine("unknown suite"); return 2;
        }
        Console.WriteLine(args[0] + ": " + passed + " passed, " + failed + " failed, " + w.Elapsed.TotalSeconds.ToString("0.0") + "s");
        return failed == 0 ? 0 : 1;
    }

    static void Perft(string name, string fen, long[] expected)
    {
        for (int d = 1; d <= expected.Length; d++)
        {
            Board b = new Board(fen);
            long n = b.Perft(d);
            Check(name + " depth " + d, n == expected[d - 1], n + " (expected " + expected[d - 1] + ")");
            Check(name + " restored", b.Hash == b.ComputeHash() && b.Hash == new Board(fen).Hash);
        }
    }

    static bool PlayUci(ChessGame g, string line)
    {
        foreach (string u in line.Split(' '))
        {
            int promo = u.Length > 4 ? " pnbrqk".IndexOf(u[4]) : 0;
            Move m;
            if (!g.TryFind(Board.ParseSquare(u.Substring(0, 2)), Board.ParseSquare(u.Substring(2, 2)), promo, out m) || !g.Play(m)) return false;
        }
        return true;
    }

    static bool Can(string fen, string uci) { return PlayUci(new ChessGame(fen), uci); }

    static void Rules()
    {
        ChessGame g = new ChessGame();
        Check("fool's mate plays", PlayUci(g, "f2f3 e7e5 g2g4 d8h4"));
        Check("fool's mate ends game", g.State == GameState.Checkmate && g.Winner == -1 && g.LegalMoves.Count == 0);
        Check("mate notation", g.Notation[3] == "Qh4#", g.Notation[3]);
        Check("no moves after mate", !Can(g.Board.ToFen(), "a2a3"));
        g.UndoLast();
        Check("undo reopens game", !g.IsOver && g.Winner == 0 && !g.Board.WhiteToMove);

        Check("stalemate", new ChessGame("7k/5Q2/6K1/8/8/8/8/8 b - - 0 1").State == GameState.Stalemate);

        const string castle = "r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1";
        Check("castle king side", Can(castle, "e1g1") && Can(castle, "e1c1"));
        g = new ChessGame(castle); PlayUci(g, "e1g1 e8c8");
        Check("castled rooks placed", g.Board.ToFen().StartsWith("2kr3r/8/8/8/8/8/8/R4RK1 w - -"), g.Board.ToFen());
        Check("no castling out of check", !Can("r3k2r/8/8/8/4r3/8/8/R3K2R w KQkq - 0 1", "e1g1"));
        Check("no castling through check", !Can("r3k3/8/8/8/5r2/8/8/R3K2R w KQq - 0 1", "e1g1"));
        Check("no castling into check", !Can("r3k3/8/8/8/6r1/8/8/R3K2R w KQq - 0 1", "e1g1"));
        Check("b-file attack allows long castle", Can("4k3/8/8/8/1r6/8/8/R3K3 w Q - 0 1", "e1c1"));
        Check("moved rook loses castling", !Can(castle, "h1h2 a8b8 h2h1 b8a8 e1g1"));
        g = new ChessGame("r3k2r/8/8/8/8/8/8/R3K2R b KQkq - 0 1"); PlayUci(g, "a8a1");
        Check("captured rook loses castling", g.Board.ToFen().EndsWith(" w Kk - 0 2"), g.Board.ToFen());

        g = new ChessGame("4k3/3p4/8/4P3/8/8/8/4K3 b - - 0 1");
        Check("en passant", PlayUci(g, "d7d5 e5d6") && g.Board.Sq[Board.ParseSquare("d5")] == 0);
        Check("en passant capture square", g.Moves[1].IsEnPassant && g.Moves[1].CaptureSquare == Board.ParseSquare("d5"));
        Check("en passant expires", !Can("4k3/3p4/8/4P3/8/8/8/4K3 b - - 0 1", "d7d5 e1e2 e8e7 e5d6"));
        Check("en passant pinned on rank", !Can("8/8/8/K2pP2r/8/8/8/4k3 w - d6 0 1", "e5d6"));

        const string promo = "3r3k/4P3/8/8/8/8/8/4K3 w - - 0 1";
        g = new ChessGame(promo);
        Check("all promotions offered", g.LegalMovesFrom(Board.ParseSquare("e7")).Count == 8);
        Check("underpromotion", PlayUci(g, "e7d8n") && g.Board.Sq[Board.ParseSquare("d8")] == Piece.Knight && g.Notation[0] == "exd8=N", g.Notation[0]);
        Check("promotion choice required", !Can(promo, "e7e8"));

        g = new ChessGame();
        PlayUci(g, "g1f3 g8f6 f3g1 f6g8");
        Check("twofold is not claimable", !g.CanClaimDraw && g.Repetitions == 2);
        PlayUci(g, "g1f3 g8f6 f3g1 f6g8");
        Check("threefold claimable, not automatic", g.CanClaimDraw && !g.IsOver);
        PlayUci(g, "g1f3 g8f6 f3g1 f6g8 g1f3 g8f6 f3g1 f6g8");
        Check("fivefold automatic", g.State == GameState.FivefoldRepetition);

        g = new ChessGame("7k/8/8/8/8/8/R7/K7 w - - 99 80"); PlayUci(g, "a2b2");
        Check("fifty-move claim", g.CanClaimDraw && g.ClaimDraw() && g.State == GameState.DrawClaimed);
        g = new ChessGame("7k/8/8/8/8/8/R7/K7 w - - 149 80"); PlayUci(g, "a2b2");
        Check("seventy-five moves automatic", g.State == GameState.SeventyFiveMoves);
        g = new ChessGame("7k/8/6K1/8/8/8/R7/8 w - - 149 80"); PlayUci(g, "a2a8");
        Check("mate beats seventy-five moves", g.State == GameState.Checkmate);

        Check("K v K dead", new ChessGame("7k/8/8/8/8/8/8/K7 w - - 0 1").State == GameState.InsufficientMaterial);
        Check("K+N v K dead", new ChessGame("7k/8/8/8/8/8/8/KN6 w - - 0 1").State == GameState.InsufficientMaterial);
        Check("same-colour bishops dead", new ChessGame("5b1k/8/8/8/8/8/8/K1B5 w - - 0 1").State == GameState.InsufficientMaterial);
        Check("opposite bishops play on", new ChessGame("2b4k/8/8/8/8/8/8/K1B5 w - - 0 1").State == GameState.Playing);
        Check("two knights play on", new ChessGame("7k/8/8/8/8/8/8/KNN5 w - - 0 1").State == GameState.Playing);

        g = new ChessGame("4k3/8/8/8/8/8/4K3/R6R w - - 0 1"); PlayUci(g, "a1d1");
        Check("file disambiguation", g.Notation[0] == "Rad1", g.Notation[0]);
        g = new ChessGame("4k3/8/8/R7/8/8/4K3/R7 w - - 0 1"); PlayUci(g, "a1a3");
        Check("rank disambiguation", g.Notation[0] == "R1a3", g.Notation[0]);

        // Random games: incremental state must always match a rebuild from scratch, and fully undo.
        Random r = new Random(7);
        bool consistent = true, undone = true;
        for (int i = 0; i < 150; i++)
        {
            g = new ChessGame();
            while (!g.IsOver && g.Moves.Count < 200)
            {
                g.Play(g.LegalMoves[r.Next(g.LegalMoves.Count)]);
                Board copy = new Board(g.Board.ToFen());
                if (g.Board.Hash != g.Board.ComputeHash() || copy.Hash != g.Board.Hash
                    || copy.WhiteKing != g.Board.WhiteKing || copy.BlackKing != g.Board.BlackKing) consistent = false;
            }
            while (g.UndoLast()) { }
            if (g.Board.ToFen() != Board.StartFen) undone = false;
        }
        Check("150 random games stay consistent", consistent);
        Check("150 random games undo to start", undone);
    }

    static void Ai()
    {
        ChessAI ai = new ChessAI(1);
        foreach (Difficulty d in new[] { Difficulty.Casual, Difficulty.Strong, Difficulty.Master })
        {
            Move m = ai.Think(new Board("6k1/5ppp/8/8/8/8/8/R3K3 w - - 0 1"), d);
            Check("mate in one, " + d, m.ToUci() == "a1a8", m.ToUci());
        }
        Board two = new Board("7k/8/8/8/8/8/R7/1R2K3 w - - 0 1");
        ChessGame g = new ChessGame(two.ToFen());
        while (!g.IsOver && g.Moves.Count < 12) g.Play(ai.Think(g.Board, Difficulty.Strong));
        Check("rook ladder mates", g.State == GameState.Checkmate && g.Winner == 1, string.Join(" ", g.Notation.ToArray()));
        Move q = ai.Think(new Board("4k3/8/8/3q4/4P3/8/8/4K3 w - - 0 1"), Difficulty.Strong);
        Check("takes a free queen", q.ToUci() == "e4d5", q.ToUci());
        Board b = new Board(); string before = b.ToFen();
        Stopwatch w = Stopwatch.StartNew();
        Move first = ai.Think(b, Difficulty.Master);
        Check("master stays in time", w.ElapsedMilliseconds < 4500, w.ElapsedMilliseconds + "ms depth " + ai.LastDepth + " nodes " + ai.LastNodes + " plays " + first.ToUci());
        Check("caller's board untouched", b.ToFen() == before && b.PlyCount == 0);
        System.Threading.Thread t = new System.Threading.Thread(delegate () { ai.Think(new Board(), Difficulty.Master); });
        t.Start(); System.Threading.Thread.Sleep(200); ai.Cancel();
        Check("cancel stops quickly", t.Join(500));
    }

    static void SelfPlay(int firstGame, int games)
    {
        // The stronger level should clearly beat the weaker one, and every move must be legal.
        int score = 0; bool legal = true; string results = "";
        for (int i = firstGame; i < firstGame + games; i++)
        {
            ChessAI ai = new ChessAI(100 + i);
            ChessGame g = new ChessGame();
            bool casualWhite = i % 2 == 0;
            while (!g.IsOver && g.Moves.Count < 160)
            {
                if (g.CanClaimDraw) { g.ClaimDraw(); break; }
                if (!g.Play(ai.Think(g.Board, g.Board.WhiteToMove == casualWhite ? Difficulty.Casual : Difficulty.Beginner))) { legal = false; break; }
            }
            int casual = casualWhite ? g.Winner : -g.Winner;
            score += casual;
            results += " " + g.State + "/" + g.Moves.Count + "ply/" + (casual > 0 ? "casual" : casual < 0 ? "beginner" : "none");
        }
        Check("all moves legal", legal);
        Check("Casual not beaten by Beginner", score >= 0, "net " + score + ":" + results);
    }
}
