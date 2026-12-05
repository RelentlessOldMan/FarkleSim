namespace FarkleSim;

// Scoring values. Standard = the rules printed with most commercial Farkle sets.
public sealed record ScoringRules(string Name, int Single1 = 100, int Single5 = 50, bool Doubling = false,
    int FourKind = 1000, int FiveKind = 2000, int SixKind = 3000, int Straight = 1500,
    int ThreePairs = 1500, int FourPlusPair = 1500, int TwoTriplets = 2500)
{
    public static readonly ScoringRules Standard = new("standard");
    // Older variant: 4/5/6 of a kind double three of a kind each time, straight 1000, three pairs 750.
    public static readonly ScoringRules Classic = new("classic", Doubling: true, Straight: 1000, ThreePairs: 750,
        FourPlusPair: 0, TwoTriplets: 0);

    public int ThreeKind(int face) => face == 1 ? 1000 : 100 * face;
    public int NKind(int face, int n) => n == 3 ? ThreeKind(face)
        : Doubling ? ThreeKind(face) << (n - 3)
        : n == 4 ? FourKind : n == 5 ? FiveKind : SixKind;
}

// A legal keep: dice kept, their score, and which dice (as a dice code).
public readonly record struct Keep(int K, int Score, int Code);

// One distinct outcome of rolling n dice, its probability, and the best keep for each number of dice kept.
public readonly record struct Roll(int Code, double P, Keep[] Opts);

// A set of dice is a "code": (count of face f) * 7^(f-1), so every multiset of up to 6 dice is below 7^6.
public static class Dice
{
    public static readonly int[] Pow7 = [1, 7, 49, 343, 2401, 16807];
    public const int Codes = 117649;
    public static int Count(int code, int f) => code / Pow7[f] % 7; // f = 0..5 for faces 1..6
    public static int Total(int code) { int s = 0; for (int f = 0; f < 6; f++) s += Count(code, f); return s; }
    public static int Of(params int[] dice) { int c = 0; foreach (var d in dice) c += Pow7[d - 1]; return c; }
    public static string Fmt(int code)
    {
        var parts = new List<string>();
        for (int f = 0; f < 6; f++) for (int i = 0; i < Count(code, f); i++) parts.Add((f + 1).ToString());
        return parts.Count == 0 ? "-" : string.Join(' ', parts);
    }
}

// Scoring tables for one rule set. A kept set is legal only if EVERY kept die is part of a scoring combination.
// The constructor fills in everything, so an instance is read-only afterwards and safe to share between threads.
public sealed class Scoring
{
    public readonly ScoringRules Rules;
    public readonly Roll[][] Rolls = new Roll[7][]; // [n] = every distinct roll of n dice
    readonly int[] full = new int[Dice.Codes];       // Unknown, -1 = some die can't score, else the score
    readonly Keep[][] opts = new Keep[Dice.Codes][];
    const int Unknown = int.MinValue;

    public Scoring(ScoringRules rules)
    {
        Rules = rules;
        Array.Fill(full, Unknown);
        for (int n = 1; n <= 6; n++)
        {
            var list = new List<Roll>();
            AllRolls(n, 0, 0, list);
            Rolls[n] = list.ToArray();
        }
    }

    public Keep[] Opts(int roll) => opts[roll];

    // Best score using ALL of these dice as one keep, or -1 if some die can't score.
    public int FullScore(int code)
    {
        if (full[code] != Unknown) return full[code];
        int best = -1, total = Dice.Total(code);
        if (total == 0) best = 0;
        else
        {
            if (total == 6)
            {
                int ones = 0, twos = 0, threes = 0, fours = 0;
                for (int g = 0; g < 6; g++)
                    switch (Dice.Count(code, g)) { case 1: ones++; break; case 2: twos++; break; case 3: threes++; break; case 4: fours++; break; }
                if (Rules.Straight > 0 && ones == 6) best = Math.Max(best, Rules.Straight);
                if (Rules.ThreePairs > 0 && twos == 3) best = Math.Max(best, Rules.ThreePairs);
                if (Rules.FourPlusPair > 0 && fours == 1 && twos == 1)
                {
                    best = Math.Max(best, Rules.FourPlusPair);
                    if (Rules.ThreePairs > 0) best = Math.Max(best, Rules.ThreePairs); // 4+2 also counts as three pairs
                }
                if (Rules.TwoTriplets > 0 && threes == 2) best = Math.Max(best, Rules.TwoTriplets);
            }
            // Every die of the lowest face present must belong to some group: branch on that group.
            int f = 0;
            while (Dice.Count(code, f) == 0) f++;
            int face = f + 1, have = Dice.Count(code, f);
            void Try(int used, int pts)
            {
                int sub = FullScore(code - used * Dice.Pow7[f]);
                if (sub >= 0 && pts + sub > best) best = pts + sub;
            }
            if (face == 1) Try(1, Rules.Single1);
            if (face == 5) Try(1, Rules.Single5);
            for (int k = 3; k <= have; k++) Try(k, Rules.NKind(face, k));
        }
        return full[code] = best;
    }

    // For each number of dice kept, the best-scoring legal keep, sorted by dice kept. Empty = Farkle.
    // More points never hurt, so for a given number of dice kept only the highest score matters.
    Keep[] KeepOptions(int roll)
    {
        var best = new Keep?[7];
        void Rec(int f, int keep)
        {
            if (f == 6)
            {
                int k = Dice.Total(keep);
                if (k == 0) return;
                int s = FullScore(keep);
                if (s >= 0 && (best[k] is not { } b || s > b.Score)) best[k] = new Keep(k, s, keep);
                return;
            }
            for (int c = 0; c <= Dice.Count(roll, f); c++) Rec(f + 1, keep + c * Dice.Pow7[f]);
        }
        Rec(0, 0);
        return best.Where(b => b.HasValue).Select(b => b!.Value).ToArray();
    }

    static readonly double[] Fact = [1, 1, 2, 6, 24, 120, 720];

    void AllRolls(int n, int f, int code, List<Roll> into)
    {
        if (f == 5)
        {
            code += (n - Dice.Total(code)) * Dice.Pow7[5];
            double ways = Fact[n];
            for (int g = 0; g < 6; g++) ways /= Fact[Dice.Count(code, g)];
            into.Add(new Roll(code, ways / Math.Pow(6, n), opts[code] = KeepOptions(code)));
            return;
        }
        for (int c = 0; c <= n - Dice.Total(code); c++) AllRolls(n, f + 1, code + c * Dice.Pow7[f], into);
    }
}

// t = turn total so far, n = dice you would roll next (6 after hot dice), roll = dice code, opts = Scoring.Opts(roll).
public interface IPolicy
{
    string Name { get; }
    Keep Choose(int t, int n, int roll, Keep[] opts);
    bool Bank(int t, int n);
}

public sealed class Optimal(Solver s) : IPolicy
{
    public string Name => "optimal (solver)";
    public Keep Choose(int t, int n, int roll, Keep[] opts) => s.BestKeep(t, n, opts);
    public bool Bank(int t, int n) => s.ShouldBank(t, n);
}

// Simple human rules.
//   bankAt[n]      : bank once your turn total is at least this with n dice left to roll (null = never)
//   throwbackDice  : when rolling at least this many dice ...
//   throwbackUnder : ... and the roll's scoring dice are worth less than this ...
//   throwbackTurn  : ... and your turn total before this roll is below throwbackTurn[n] (null = no limit),
//                    keep ONE scoring die (a 1 if you have one, else a 5) and reroll the rest.
//   firstRollUnder : on the first roll of a turn, use this line instead of throwbackUnder.
public class ThresholdRules(string name, int?[] bankAt, int throwbackDice = 7, int throwbackUnder = 0,
    double[]? throwbackTurn = null, int? firstRollUnder = null) : IPolicy
{
    public string Name => name;
    public int?[] BankAt => bankAt;
    public int ThrowbackDice => throwbackDice;
    public int ThrowbackUnder => throwbackUnder;
    public double[]? ThrowbackTurn => throwbackTurn;
    public int? FirstRollUnder => firstRollUnder;

    public virtual Keep Choose(int t, int n, int roll, Keep[] opts)
    {
        var everything = opts[^1]; // most dice kept = all scoring dice
        int under = t == 0 && n == 6 && firstRollUnder is { } first ? first : throwbackUnder;
        double turnLimit = throwbackTurn?[n] ?? double.PositiveInfinity;
        if (n >= throwbackDice && everything.Score < under && t < turnLimit && everything.K < n && opts[0].K == 1)
            return opts[0]; // the best single die: 100 for a 1, else 50 for a 5
        return everything;
    }

    public virtual bool Bank(int t, int n) => bankAt[n == 0 ? 6 : n] is { } limit && t >= limit;
}

// Folk strategy: keep everything; bank at `threshold`, or when fewer than minDice dice remain.
public sealed class BankWhenDiceLeft(string name, int threshold, int minDice) : ThresholdRules(name, new int?[7])
{
    public override bool Bank(int t, int n) => t >= threshold || (n == 0 ? 6 : n) < minDice;
}

// ChatGPT's keep advice: hot dice or banking anyway -> keep everything; otherwise keep the best n-of-a-kind
// alone (rerolling loose 1s/5s), or with only loose 1s/5s keep one (a 1 first).
public sealed class ChatGpt(string name, int?[] bankAt, Scoring sc) : ThresholdRules(name, bankAt)
{
    public override Keep Choose(int t, int n, int roll, Keep[] opts)
    {
        var everything = opts[^1];
        if (everything.K == n || Bank(t + everything.Score, n - everything.K)) return everything;
        Keep? kind = null;
        for (int f = 0; f < 6; f++)
        {
            int c = Dice.Count(roll, f);
            if (c < 3) continue;
            var k = new Keep(c, sc.FullScore(c * Dice.Pow7[f]), c * Dice.Pow7[f]);
            if (kind is not { } b || k.Score > b.Score) kind = k;
        }
        return kind ?? opts.First(o => o.K == 1);
    }
}

public static class Strategies
{
    const double Inf = double.PositiveInfinity;
    public static int?[] Flat(int points) => [points, points, points, points, points, points, points];
    public static readonly int?[] SimpleBank = [null, 300, 300, 500, 1050, 3100, null];
    public static readonly int?[] GptBank = [null, 300, 250, 400, 950, 2750, null];
    public static readonly double[] SimpleTurn = [0, 0, 0, 0, 0, 500, Inf]; // 5 dice: only while under 500

    // The recommended cheat sheet (see README):
    //   1. Rolling 6 dice and the scoring dice are worth < 350 (< 500 on the turn's first roll)
    //      -> keep ONE (a 1, else a 5), reroll 5.
    //   2. Rolling 5 dice: same, but only while your turn total is under 500.
    //   3. Otherwise keep every scoring die.
    //   4. Bank at: 1-2 dice left 300, 3 dice 500, 4 dice 1050, 5 dice 3100, 6 dice never
    //      (with the 500-minimum house rule, 1-2 dice become 500 automatically).
    public static readonly ThresholdRules Simple = new("simple rules", SimpleBank, 5, 350, SimpleTurn, 500);
    // Without a minimum to bank, the first-roll clause costs a little, so leave it out.
    public static readonly ThresholdRules SimpleNoMin = new("simple rules", SimpleBank, 5, 350, SimpleTurn);
    public static ThresholdRules SimpleFor(int minBank) => minBank > 0 ? Simple : SimpleNoMin;

    public static ThresholdRules KeepAllBankAt(int points) => new($"folk: keep everything, bank at {points}", Flat(points));
}

// xoshiro256** — fast, seedable, one per thread. (Same generator as FlipSevenSim.)
public sealed class Rng
{
    ulong s0, s1, s2, s3;
    public Rng(ulong seed)
    {
        s0 = SplitMix(ref seed); s1 = SplitMix(ref seed); s2 = SplitMix(ref seed); s3 = SplitMix(ref seed);
    }
    static ulong SplitMix(ref ulong x)
    {
        ulong z = x += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
    public ulong Next()
    {
        ulong result = ulong.RotateLeft(s1 * 5, 7) * 9;
        ulong t = s1 << 17;
        s2 ^= s0; s3 ^= s1; s1 ^= s2; s0 ^= s3; s2 ^= t; s3 = ulong.RotateLeft(s3, 45);
        return result;
    }
    public int Below(int n) => (int)((Next() >> 32) * (ulong)n >> 32);
}

// Monte Carlo: actually roll dice, turn by turn and game by game.
public static class Sim
{
    const int Chunks = 96;

    public static int RollDice(Rng rng, int n)
    {
        int code = 0;
        for (int i = 0; i < n; i++) code += Dice.Pow7[rng.Below(6)];
        return code;
    }

    // One turn; returns points banked (0 on a Farkle). A turn worth less than minBank can't be banked.
    // mustBeat >= 0: final-round turn, keep rolling until the turn total exceeds it, then bank.
    public static int PlayTurn(IPolicy p, Scoring sc, Rng rng, int minBank, int mustBeat = -1)
    {
        int t = 0, n = 6;
        while (true)
        {
            int roll = RollDice(rng, n);
            var opts = sc.Opts(roll);
            if (opts.Length == 0) return 0;
            var keep = mustBeat >= 0 && t + opts[^1].Score > mustBeat ? opts[^1] : p.Choose(t, n, roll, opts);
            t += keep.Score;
            n = n == keep.K ? 6 : n - keep.K; // hot dice: all six come back
            if (mustBeat >= 0) { if (t > mustBeat && t >= minBank) return t; }
            else if (t >= minBank && p.Bank(t, n)) return t;
        }
    }

    // Two-player game to `target`. When someone reaches it, the other gets one last turn to beat it.
    // Returns 0 if `a` wins, 1 if `b` wins. `a` always goes first (callers alternate seats).
    public static int PlayGame(IPolicy a, IPolicy b, Scoring sc, Rng rng, int minBank, int target = 10000)
    {
        IPolicy[] players = [a, b];
        var scores = new int[2];
        for (int turn = 0; ; turn++)
        {
            int p = turn % 2;
            scores[p] += PlayTurn(players[p], sc, rng, minBank);
            if (scores[p] >= target)
            {
                int q = 1 - p;
                scores[q] += PlayTurn(players[q], sc, rng, minBank, scores[p] - scores[q]);
                return scores[q] > scores[p] ? q : p;
            }
        }
    }

    static (long Lo, long Hi) Range(long total, int c) => (total * c / Chunks, total * (c + 1) / Chunks);

    // Mean points per turn and its standard error. Same seed = same dice, so strategies compare paired.
    public static (double Mean, double Se) TurnStats(IPolicy p, Scoring sc, long turns, ulong seed, int minBank)
    {
        var sum = new double[Chunks];
        var sumSq = new double[Chunks];
        Parallel.For(0, Chunks, c =>
        {
            var rng = new Rng(seed * 1_000_003UL + (ulong)c);
            var (lo, hi) = Range(turns, c);
            double s = 0, s2 = 0;
            for (long i = lo; i < hi; i++) { double x = PlayTurn(p, sc, rng, minBank); s += x; s2 += x * x; }
            sum[c] = s; sumSq[c] = s2;
        });
        double mean = sum.Sum() / turns, variance = sumSq.Sum() / turns - mean * mean;
        return (mean, Math.Sqrt(variance / turns));
    }

    // Win rate of a vs b, alternating who goes first. Returns (win rate, standard error).
    public static (double P, double Se) HeadToHead(IPolicy a, IPolicy b, Scoring sc, long games, ulong seed, int minBank)
    {
        var wins = new long[Chunks];
        Parallel.For(0, Chunks, c =>
        {
            var rng = new Rng(seed * 1_000_003UL + (ulong)c);
            var (lo, hi) = Range(games, c);
            long w = 0;
            for (long g = lo; g < hi; g++)
                w += g % 2 == 0 ? (PlayGame(a, b, sc, rng, minBank) == 0 ? 1 : 0)
                                : (PlayGame(b, a, sc, rng, minBank) == 1 ? 1 : 0);
            wins[c] = w;
        });
        double pr = (double)wins.Sum() / games;
        return (pr, Math.Sqrt(pr * (1 - pr) / games));
    }
}
