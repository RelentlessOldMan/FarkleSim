namespace FarkleSim;

// A turn policy that can depend on the game score (points): me = my banked score, opp = the opponent's.
public interface IGamePolicy
{
    string Name { get; }
    IPolicy At(int me, int opp);
}

// Score-blind strategies play the same turn whatever the score.
public sealed class ScoreBlind(IPolicy p) : IGamePolicy
{
    public string Name => p.Name;
    public IPolicy At(int me, int opp) => p;
}

// Exact two-player game: the chance of WINNING a game to `target`, for every pair of scores, with both players
// playing to win. When someone banks to `target` or more, the other player gets one last turn and must pass them.
//
// P[a, b] = chance that the player about to roll wins, holding a while the opponent holds b (both in steps of 50).
// Inside a turn it is the single-turn solver again, with different payoffs:
//     bank t      -> 1 - P[b, a + t]                      (the opponent moves next)
//     bank t to reach the target -> 1 - (chance the opponent's last turn passes you)
//     Farkle      -> 1 - P[b, a]
// Banking raises a + b, so states are solved from high totals down. A Farkle returns to (b, a) with the same total,
// so P[a, b] and P[b, a] depend on each other; each pair is solved together by a 1-D root find (secant method).
public sealed class Endgame
{
    public const int Step = Solver.Step;
    public readonly Scoring Sc;
    public readonly int T, Extra, MinSteps;   // target, how far past the target a turn can run, smallest bank (steps)
    public readonly double[,] P;
    readonly double[,] need;                 // need[m, n] = chance to add at least m more steps holding n dice
    readonly Group[][] groups = new Group[7][];
    readonly double[] farkleP = new double[7];
    const int MaxKeep = 60;                  // largest single keep is 3000 points

    // Rolls that offer the same keeps play the same, so they are merged (with their total probability).
    readonly record struct Group(double P, Keep[] Opts, int Roll);

    public Endgame(Scoring sc, int target = 10000, int minBank = 500, int extra = 6000)
    {
        Sc = sc; T = target / Step; Extra = extra / Step; MinSteps = Math.Max(1, (minBank + Step - 1) / Step);
        for (int n = 1; n <= 6; n++)
        {
            farkleP[n] = sc.Rolls[n].Where(r => r.Opts.Length == 0).Sum(r => r.P);
            groups[n] = sc.Rolls[n].Where(r => r.Opts.Length > 0)
                .GroupBy(r => string.Join(",", r.Opts.Select(o => $"{o.K}:{o.Score}")))
                .Select(g => new Group(g.Sum(r => r.P), g.First().Opts, g.First().Code)).ToArray();
        }
        int top = T + Extra + MaxKeep + 2;
        need = new double[top + 1, 7];
        for (int m = 0; m <= top; m++)
            for (int n = 1; n <= 6; n++)
            {
                if (m == 0) { need[m, n] = 1; continue; }
                double v = 0;
                foreach (var g in groups[n])
                {
                    double best = 0;
                    foreach (var o in g.Opts) best = Math.Max(best, need[Math.Max(0, m - o.Score / Step), n == o.K ? 6 : n - o.K]);
                    v += g.P * best;
                }
                need[m, n] = v;
            }
        P = new double[T, T];
        for (int s = 2 * T - 2; s >= 0; s--)
        {
            int lo = Math.Max(0, s - T + 1), hi = s / 2;
            Parallel.For(lo, hi + 1, a => SolvePair(a, s - a));
        }
    }

    // Chance that the chaser's last turn passes the leader (scores in steps).
    public double ChaserWins(int leader, int chaser) => need[Math.Min(need.GetLength(0) - 1, Math.Max(leader - chaser + 1, MinSteps)), 6];

    void SolvePair(int a, int b)
    {
        // x = P[b, a]. H(x) = (value of x implied by playing both turns) - x, strictly decreasing with one root.
        double H(double x) => a == b ? Turn(a, b, 1 - x) - x : Turn(b, a, 1 - Turn(a, b, 1 - x)) - x;
        double x0 = 0.5, h0 = H(x0), x1 = Math.Clamp(x0 + h0, 0, 1), h1 = H(x1);
        for (int it = 0; it < 100 && Math.Abs(h1) > 1e-14 && h1 != h0; it++)
        {
            double x2 = Math.Clamp(x1 - h1 * (x1 - x0) / (h1 - h0), 0, 1);
            (x0, h0, x1) = (x1, h1, x2);
            h1 = H(x1);
        }
        P[b, a] = x1;
        P[a, b] = Turn(a, b, 1 - x1);
    }

    // Value tables for one turn: W[i, n] (before deciding to bank), R[i, n] (value of rolling), Bank[i] (value of banking i).
    public sealed class Table(int top)
    {
        public readonly int Top = top;
        public readonly double[,] W = new double[top + MaxKeep + 1, 7], R = new double[top + MaxKeep + 1, 7];
        public readonly double[] Bank = new double[top + MaxKeep + 1];
        public double V(int i, int n) => W[i, n == 0 ? 6 : n];
    }

    // Win chance at the start of a turn holding a vs b, if a Farkle is worth `farkle` to the roller.
    double Turn(int a, int b, double farkle) => Fill(a, b, farkle, null);

    public Table TableAt(int a, int b)
    {
        var tab = new Table(T + Extra - a);
        Fill(a, b, 1 - P[b, a], tab);
        return tab;
    }

    double Fill(int a, int b, double farkle, Table? tab)
    {
        int top = T + Extra - a;
        tab ??= new Table(top);
        var W = tab.W; var R = tab.R; var bank = tab.Bank;
        for (int i = 1; i < bank.Length; i++)
            bank[i] = a + i >= T ? 1 - ChaserWins(a + i, b) : 1 - P[b, a + i];
        for (int i = top; i < bank.Length; i++) for (int n = 1; n <= 6; n++) W[i, n] = R[i, n] = bank[i];
        for (int i = top - 1; i >= 0; i--)
            for (int n = 1; n <= 6; n++)
            {
                double r = farkleP[n] * farkle;
                foreach (var g in groups[n])
                {
                    double best = 0;
                    foreach (var o in g.Opts) best = Math.Max(best, W[i + o.Score / Step, n == o.K ? 6 : n - o.K]);
                    r += g.P * best;
                }
                R[i, n] = r;
                W[i, n] = i >= MinSteps ? Math.Max(bank[i], r) : r;
            }
        return R[0, 6];
    }

    // Playing to win at a given score (points).
    public sealed class ToWin(Endgame e) : IGamePolicy
    {
        public string Name => "play to win (solver)";
        public IPolicy At(int me, int opp) => new AtScore(e.TableAt(me / Step, opp / Step), e.MinSteps);
    }

    sealed class AtScore(Table tab, int minSteps) : IPolicy
    {
        public string Name => "play to win";
        public bool Bank(int t, int n)
        {
            int i = t / Step;
            return i >= tab.Top || (i >= minSteps && tab.Bank[i] >= tab.R[i, n == 0 ? 6 : n]);
        }
        public Keep Choose(int t, int n, int roll, Keep[] opts)
        {
            int i = t / Step;
            var best = opts[0];
            double bv = tab.V(i + best.Score / Step, n - best.K);
            foreach (var o in opts)
            {
                double v = tab.V(i + o.Score / Step, n - o.K);
                if (v > bv) { best = o; bv = v; }
            }
            return best;
        }
    }

    // How one turn ends under a policy, starting from score a: dist[i] = chance of banking i steps; plus the Farkle chance.
    // A turn that runs past the target by Extra is banked.
    public (double[] Dist, double Farkle) Outcome(IPolicy p, int a)
    {
        int top = T + Extra - a;
        var reach = new double[top + MaxKeep + 1, 7];
        var dist = new double[top + MaxKeep + 1];
        double farkle = 0;
        reach[0, 6] = 1;
        for (int i = 0; i < reach.GetLength(0); i++)
            for (int n = 1; n <= 6; n++)
            {
                double m = reach[i, n];
                if (m == 0) continue;
                if (i >= top || (i >= MinSteps && p.Bank(i * Step, n))) { dist[i] += m; continue; }
                farkle += m * farkleP[n];
                foreach (var g in groups[n])
                {
                    var k = p.Choose(i * Step, n, g.Roll, g.Opts);
                    reach[i + k.Score / Step, n == k.K ? 6 : n - k.K] += m * g.P;
                }
            }
        return (dist, farkle);
    }

    // Win chance at (a, b) if p plays this one turn, and both players play to win afterwards.
    public double OneTurn(IPolicy p, int a, int b)
    {
        var (dist, farkle) = Outcome(p, a);
        double v = farkle * (1 - P[b, a]);
        for (int i = 1; i < dist.Length; i++)
            if (dist[i] > 0) v += dist[i] * (a + i >= T ? 1 - ChaserWins(a + i, b) : 1 - P[b, a + i]);
        return v;
    }

    // Exact match between two game policies. Returns x's chance to win with seats alternating, and the tables
    // EX[a, b] (x to move, x holds a, y holds b) and EY[b, a] (y to move). Last turns are played to pass, optimally.
    public (double Win, double[,] EX, double[,] EY) Match(IGamePolicy x, IGamePolicy y)
    {
        var ex = new double[T, T];
        var ey = new double[T, T];
        // A score-blind policy ends a turn the same way whatever the opponent holds, so cache its outcomes by score.
        var cache = new System.Collections.Concurrent.ConcurrentDictionary<(IPolicy, int), (double[], double)>();
        (double[], double) Out(IGamePolicy g, IPolicy p, int a) =>
            g is not ToWin ? cache.GetOrAdd((p, a), k => Outcome(k.Item1, k.Item2)) : Outcome(p, a);
        for (int s = 2 * T - 2; s >= 0; s--)
        {
            int lo = Math.Max(0, s - T + 1), hi = Math.Min(T - 1, s);
            Parallel.For(lo, hi + 1, a =>
            {
                int b = s - a;
                var (dx, px) = Out(x, x.At(a * Step, b * Step), a);
                var (dy, py) = Out(y, y.At(b * Step, a * Step), b);
                double cx = 0, cy = 0;
                for (int i = 1; i < dx.Length; i++)
                    if (dx[i] > 0) cx += dx[i] * (a + i >= T ? 1 - ChaserWins(a + i, b) : 1 - ey[b, a + i]);
                for (int i = 1; i < dy.Length; i++)
                    if (dy[i] > 0) cy += dy[i] * (b + i >= T ? 1 - ChaserWins(b + i, a) : 1 - ex[a, b + i]);
                ex[a, b] = (cx + px * (1 - cy - py)) / (1 - px * py);
                ey[b, a] = cy + py * (1 - ex[a, b]);
            });
        }
        return ((ex[0, 0] + 1 - ey[0, 0]) / 2, ex, ey);
    }
}

// The simple rules plus score-aware banking (keeping stays the same):
//   close: once you hold closeAt or more (and lead), bank as soon as allowed with 1-4 dice, and at closeBig with 5-6.
//   chase: once the opponent holds chaseAt or more and leads you, keep rolling until the turn is worth at least
//          f4 x the gap with 4 dice, f56 x the gap with 5-6 dice (never less than the usual bank point).
public sealed class EndgameRules(string name, ThresholdRules basis, int closeAt, int closeBig, int chaseAt, double f4, double f56)
    : IGamePolicy
{
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, ThresholdRules> made = new();
    public string Name => name;
    public IPolicy At(int me, int opp)
    {
        var bank = (int?[])basis.BankAt.Clone();
        if (me >= closeAt && me > opp)
        {
            for (int n = 1; n <= 4; n++) bank[n] = 0;
            bank[5] = bank[6] = closeBig;
        }
        else if (opp >= chaseAt && opp > me)
        {
            int gap = opp - me;
            bank[4] = Math.Max(bank[4] ?? 0, (int)(f4 * gap));
            if (f56 > 0) bank[5] = Math.Max(bank[5] ?? 0, (int)(f56 * gap));
            if (f56 > 0) bank[6] = (int)(f56 * gap);
        }
        else return basis;
        // Same bank points -> same policy object, so Match can reuse its turn outcomes.
        return made.GetOrAdd(string.Join(",", bank), _ =>
            new ThresholdRules(name, bank, basis.ThrowbackDice, basis.ThrowbackUnder, basis.ThrowbackTurn, basis.FirstRollUnder));
    }
}
