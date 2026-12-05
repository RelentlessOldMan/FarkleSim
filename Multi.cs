namespace FarkleSim;

// Score-based changes to a score-blind policy, for games with any number of players.
// "lead" is the best score among the OTHER players. Keeping is unchanged; only banking moves.
//   margin:  a bank that would take you to the target needs to reach target + margin (otherwise keep rolling).
//   closeAt: once you hold closeAt or more and lead, bank at the minimum with 1-4 dice.
//   chaseAt: once the leader holds chaseAt or more and is ahead of you, with 1-4 dice don't bank a turn
//            worth less than chase x (how far behind you are).
public sealed class ScoreRules(string name, IPolicy basis, int margin = 0, int closeAt = int.MaxValue,
    int chaseAt = int.MaxValue, double chase = 0, int target = 10000) : IGamePolicy
{
    public string Name => name;

    public IPolicy At(int me, int lead)
    {
        bool close = me >= closeAt && me > lead;
        int need = lead >= chaseAt && lead > me ? (int)(chase * (lead - me)) : 0;
        if (margin == 0 && !close && need == 0) return basis;
        return new Turn(basis, me, target, margin, close, need);
    }

    sealed class Turn(IPolicy basis, int me, int target, int margin, bool close, int need) : IPolicy
    {
        public string Name => basis.Name;
        public Keep Choose(int t, int n, int roll, Keep[] opts) => basis.Choose(t, n, roll, opts);
        public bool Bank(int t, int n)
        {
            int d = n == 0 ? 6 : n;
            bool bank = basis.Bank(t, n) || (close && d <= 4);
            if (need > 0 && d <= 4 && t < need) bank = false;
            if (me + t >= target && me + t < target + margin) bank = false;
            return bank;
        }
    }
}

public static class Multi
{
    const int Chunks = 96;

    // A game for players.Length players to `target`; seat 0 goes first. When someone reaches the target, every
    // other player gets one last turn and must pass the best score so far. Returns the winner's seat.
    public static int PlayGame(IGamePolicy[] players, Scoring sc, Rng rng, int minBank, int target = 10000)
    {
        int k = players.Length;
        Span<int> s = stackalloc int[k];
        for (int turn = 0; ; turn++)
        {
            int p = turn % k;
            int lead = 0;
            for (int q = 0; q < k; q++) if (q != p) lead = Math.Max(lead, s[q]);
            s[p] += Sim.PlayTurn(players[p].At(s[p], lead), sc, rng, minBank);
            if (s[p] < target) continue;
            int best = p;
            for (int j = 1; j < k; j++)
            {
                int q = (p + j) % k;
                s[q] += Sim.PlayTurn(players[q].At(s[q], s[best]), sc, rng, minBank, s[best] - s[q]);
                if (s[q] > s[best]) best = q;
            }
            return best;
        }
    }

    // How much `x` gains over `basis` in one seat of a k-player game where everyone else plays `basis`.
    // Each game is played twice with the same seed: once with x in the seat, once with basis there.
    // The seat rotates. Returns x's win rate and the paired difference (x - basis) with its standard error.
    public static (double Win, double Gain, double Se) Edge(IGamePolicy x, IGamePolicy basis, int k, Scoring sc,
        long games, ulong seed, int minBank)
    {
        var win = new long[Chunks];
        var sum = new long[Chunks];
        var sumSq = new long[Chunks];
        Parallel.For(0, Chunks, c =>
        {
            var lo = games * c / Chunks; var hi = games * (c + 1) / Chunks;
            var table = new IGamePolicy[k];
            long w = 0, d = 0, d2 = 0;
            for (long g = lo; g < hi; g++)
            {
                int seat = (int)(g % k);
                ulong gs = seed * 1_000_003UL + (ulong)g;
                Array.Fill(table, basis); table[seat] = x;
                int a = Multi.PlayGame(table, sc, new Rng(gs), minBank) == seat ? 1 : 0;
                table[seat] = basis;
                int b = Multi.PlayGame(table, sc, new Rng(gs), minBank) == seat ? 1 : 0;
                w += a; d += a - b; d2 += (a - b) * (a - b);
            }
            win[c] = w; sum[c] = d; sumSq[c] = d2;
        });
        double n = games, mean = sum.Sum() / n;
        return (win.Sum() / n, mean, Math.Sqrt((sumSq.Sum() / n - mean * mean) / n));
    }
}
