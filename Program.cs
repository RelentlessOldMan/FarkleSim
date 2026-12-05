using System.Diagnostics;
using System.Globalization;
using System.Text;
using FarkleSim;

// Usage: FarkleSim <mode> [args] [--min-bank N]   (default minimum 500: a turn under 500 can't be banked)
var argv = args.ToList();
int minBank = 500;
int mi = argv.IndexOf("--min-bank");
if (mi >= 0) { minBank = int.Parse(argv[mi + 1]); argv.RemoveRange(mi, 2); }
var mode = argv.Count > 0 ? argv[0] : "bench";
string Arg(int i, string def) => argv.Count > i ? argv[i] : def;
string variant = $"min{minBank}";
const int Cap = 30000;

Directory.CreateDirectory("results");
var sw = Stopwatch.StartNew();
var log = new StringBuilder();
void Say(string s = "") { Console.WriteLine(s); log.AppendLine(s); }
void Section(string title) => Say($"\n=== {title} " + new string('=', Math.Max(0, 70 - title.Length)));
static string F(double x, string fmt = "F2") => x.ToString(fmt, CultureInfo.InvariantCulture);

var std = new Scoring(ScoringRules.Standard);
Solver? solverCache = null;
Solver Solve() => solverCache ??= new Solver(std, Cap, minBank);
var simple = Strategies.SimpleFor(minBank);
// "Keep everything, bank at 300" plays the same as "bank at 500" once you can't bank under 300.
var folk = Strategies.KeepAllBankAt(minBank >= 300 ? 500 : 300);
double Exact(IPolicy p, Scoring? sc = null) => Solver.TurnValue(p, sc ?? std, Cap, minBank);
int failures = 0;

Say(minBank > 0 ? $"House rule: a turn worth less than {minBank} can't be banked." : "No minimum to bank.");
switch (mode)
{
    case "bench": Bench(); break;
    case "solve": SolveMode(); break;
    case "compare": Compare(); break;
    case "sim": SimMode(long.Parse(Arg(1, "400000"))); break;
    case "h2h": H2H(long.Parse(Arg(1, "40000"))); break;
    case "prove": SolveMode(); Compare(); SimMode(400_000); H2H(40_000); break;
    case "diff": Diff(); break;
    case "keeps": Keeps(); break;
    case "test": Tests(); break;
    case "endgame": EndgameMode(); break;
    case "endrules": EndRules(); break;
    case "endgain": EndGain(); break;
    case "reach": Reach(); break;
    case "mp": Mp(long.Parse(Arg(1, "2000000"))); break;
    case "bankat": BankAt(long.Parse(Arg(1, "400000"))); break;
    default:
        Console.Error.WriteLine("modes: bench solve compare sim h2h prove diff keeps test endgame endrules endgain mp [games] bankat [games] reach  [--min-bank N]");
        Environment.Exit(2);
        break;
}
Say($"\nDone in {F(sw.Elapsed.TotalSeconds, "F1")}s");
File.WriteAllText($"results/{mode}_{variant}_log.txt", log.ToString());
Environment.Exit(failures == 0 ? 0 : 1);

void Bench()
{
    var t0 = Stopwatch.StartNew();
    var s = Solve();
    Say($"solve (cap {Cap}): {F(t0.Elapsed.TotalSeconds)}s  optimal={F(s.TurnEv, "F4")}");
    t0.Restart();
    double ev = Exact(simple);
    Say($"exact evaluation of the simple rules: {F(t0.Elapsed.TotalSeconds)}s  {F(ev, "F4")}");
    t0.Restart();
    var (mean, _) = Sim.TurnStats(simple, std, 4_000_000, 1, minBank);
    Say($"4M simulated turns (all cores): {F(t0.Elapsed.TotalSeconds)}s  mean={F(mean)}");
    t0.Restart();
    var (p, _) = Sim.HeadToHead(simple, new Optimal(s), std, 400_000, 1, minBank);
    Say($"400k games to 10,000 (all cores): {F(t0.Elapsed.TotalSeconds)}s  simple wins {F(100 * p, "F1")}%");
}

// Optimal value, the cap check, and the exact banking thresholds.
void SolveMode()
{
    var s = Solve();
    Section("1. Optimal single-turn play (exact dynamic programming)");
    Say($"Expected points per turn, playing perfectly: {F(s.TurnEv)}");
    Say($"(cap check: solving with cap 50,000 gives {F(new Solver(std, 50000, minBank).TurnEv, "F4")})");
    Say("\nBank as soon as your turn total reaches:");
    var csv = new StringBuilder("dice,bankAt\n");
    for (int n = 1; n <= 6; n++)
    {
        int first = Enumerable.Range(1, Cap / Solver.Step).Select(i => i * Solver.Step).First(t => s.ShouldBank(t, n));
        Say($"  {n} dice left to roll: {first,6}");
        csv.AppendLine($"{n},{first}");
    }
    File.WriteAllText($"results/solve_{variant}.csv", csv.ToString());
}

// Exact points per turn for the simple rules, ablations, folk strategies and ChatGPT's advice.
void Compare()
{
    var s = Solve();
    double best = s.TurnEv;
    var csv = new StringBuilder("strategy,ptsPerTurn,vsOptimal\n");
    void Row(string name, double v)
    {
        Say($"  {name,-58} {F(v),9} {(v - best).ToString("+0.00;-0.00", CultureInfo.InvariantCulture),11}");
        csv.AppendLine($"\"{name}\",{F(v, "F4")},{F(v - best, "F4")}");
    }

    Section("2. Simple rules vs optimal (exact expected points per turn)");
    Say($"  {"strategy",-58} {"pts/turn",9} {"vs optimal",11}");
    Row("optimal (solver)", best);
    var five = new double[] { 0, 0, 0, 0, 0, 500, double.PositiveInfinity };
    var baselines = new List<IPolicy>
    {
        simple,
        new ThresholdRules("ablation: simple banking, but keep every scoring die", simple.BankAt),
        new ThresholdRules("ablation: simple keeping, but always bank at 500", Strategies.Flat(500), 5, 350, five,
            simple.FirstRollUnder),
        new ThresholdRules("ablation: rule 2 off (6-dice throwback only)", simple.BankAt, 6, 350, null, simple.FirstRollUnder),
        new ThresholdRules("ablation: rule 2 without the 500 limit", simple.BankAt, 5, 350, null, simple.FirstRollUnder),
    };
    if (minBank < 300) baselines.Add(Strategies.KeepAllBankAt(300));
    baselines.Add(Strategies.KeepAllBankAt(500));
    baselines.Add(Strategies.KeepAllBankAt(1000));
    baselines.Add(new BankWhenDiceLeft("folk: keep everything, bank at 1000 or with < 3 dice", 1000, 3));
    foreach (var b in baselines) Row(b.Name, Exact(b));

    Section("ChatGPT's advice, scored the same way");
    Row("ChatGPT (its banking + its keep advice)", Exact(new ChatGpt("gpt", Strategies.GptBank, std)));
    Row("ChatGPT banking numbers + our keep rules", Exact(new ThresholdRules("x", Strategies.GptBank,
        simple.ThrowbackDice, simple.ThrowbackUnder, simple.ThrowbackTurn, simple.FirstRollUnder)));
    Row("our banking numbers + ChatGPT keep advice", Exact(new ChatGpt("x", simple.BankAt, std)));

    Section("Same simple rules under the older 'classic' scoring (doubling, straight 1000)");
    var classic = new Scoring(ScoringRules.Classic);
    double cBest = new Solver(classic, Cap, minBank).TurnEv, cSimple = Exact(simple, classic);
    Say($"  optimal {F(cBest)}   simple rules {F(cSimple)}   ({(cSimple - cBest).ToString("+0.00;-0.00", CultureInfo.InvariantCulture)})");
    csv.AppendLine($"\"classic scoring: optimal\",{F(cBest, "F4")},0");
    csv.AppendLine($"\"classic scoring: simple rules\",{F(cSimple, "F4")},{F(cSimple - cBest, "F4")}");

    Section("Start-of-turn keep choices (6 dice, 0 points): expected final turn score, * = best");
    foreach (var dice in new[] { new[] { 1, 5, 2, 3, 4, 4 }, [5, 5, 2, 3, 4, 6], [1, 1, 2, 3, 4, 6], [1, 5, 5, 2, 3, 6],
                 [2, 2, 2, 1, 4, 6], [2, 2, 2, 5, 4, 6], [1, 1, 1, 5, 4, 6], [3, 3, 3, 1, 4, 6], [4, 4, 4, 1, 3, 6], [4, 4, 4, 5, 2, 3] })
    {
        int roll = Dice.Of(dice);
        var ranked = s.Ranked(0, 6, std.Opts(roll));
        Say($"  roll {Dice.Fmt(roll),-12} " + string.Join("   ",
            ranked.Select((r, i) => $"{(i == 0 ? '*' : ' ')}{Dice.Fmt(r.Keep.Code)}: {F(r.V, "F0")}")));
    }
    File.WriteAllText($"results/compare_{variant}.csv", csv.ToString());
}

// Real dice: simulated turns land within random error of the exact values.
void SimMode(long turns)
{
    var opt = new Optimal(Solve());
    Section($"3. Real dice: {turns:N0} simulated turns per strategy");
    Say($"  {"strategy",-58} {"simulated",9} {"+/- 2se",8} {"exact",8}");
    var csv = new StringBuilder("strategy,simulated,se,exact\n");
    foreach (var (p, ex) in new (IPolicy, double)[] { (opt, Solve().TurnEv), (simple, Exact(simple)), (folk, Exact(folk)) })
    {
        var (mean, se) = Sim.TurnStats(p, std, turns, 11, minBank);
        bool bad = Math.Abs(mean - ex) >= 3 * se;
        if (bad) failures++;
        Say($"  {p.Name,-58} {F(mean),9} {F(2 * se),8} {F(ex),8}{(bad ? "   <-- MISMATCH" : "")}");
        csv.AppendLine($"\"{p.Name}\",{F(mean, "F4")},{F(se, "F4")},{F(ex, "F4")}");
    }
    Say("  (all three roll from the same random stream, so they tend to drift together)");
    File.WriteAllText($"results/sim_{variant}.csv", csv.ToString());
}

void H2H(long games)
{
    var opt = new Optimal(Solve());
    Section($"4. Head-to-head games to 10,000 ({games:N0} games each, seats alternate)");
    var csv = new StringBuilder("a,b,winRateA,se\n");
    foreach (var (a, b) in new (IPolicy, IPolicy)[] { (simple, opt), (opt, folk), (simple, folk) })
    {
        var (p, se) = Sim.HeadToHead(a, b, std, games, 7, minBank);
        Say($"  {a.Name,-18} beats {b.Name,-38} {F(100 * p, "F1"),5}%  (+/- {F(200 * se, "F1")})");
        csv.AppendLine($"\"{a.Name}\",\"{b.Name}\",{F(p, "F4")},{F(se, "F4")}");
    }
    File.WriteAllText($"results/h2h_{variant}.csv", csv.ToString());
}

// Where the simple rules differ from perfect play, and what each difference costs.
// Plays the rules forward from the start of a turn, tracking exactly how likely every spot is. At each spot where
// the rules choose differently, cost = (value of the perfect choice) - (value of the rules' choice), both played
// perfectly afterwards. Probability x cost, summed over all spots, equals the total gap exactly.
void Diff()
{
    var s = Solve();
    const int Step = Solver.Step;
    var reach = new double[s.N + 1, 7];
    reach[0, 6] = 1;
    var keepCost = new Dictionary<(int, string, string, string), (double P, double Cost, int Lo, int Hi)>();
    var bankCost = new Dictionary<(int, string), (double P, double Cost, int Lo, int Hi)>();
    void Add<TK>(Dictionary<TK, (double P, double Cost, int Lo, int Hi)> d, TK key, double q, double c, int t) where TK : notnull
    {
        var e = d.TryGetValue(key, out var x) ? x : (0, 0, int.MaxValue, int.MinValue);
        d[key] = (e.P + q, e.Cost + q * c, Math.Min(e.Lo, t), Math.Max(e.Hi, t));
    }
    double total = 0;
    for (int i = 0; i < s.N; i++)
    {
        int t = i * Step;
        for (int n = 1; n <= 6; n++)
        {
            double p = reach[i, n];
            if (p < 1e-15) continue;
            foreach (var roll in std.Rolls[n])
            {
                if (roll.Opts.Length == 0) continue;
                double q = p * roll.P;
                var k = simple.Choose(t, n, roll.Code, roll.Opts);
                var bk = s.BestKeep(t, n, roll.Opts);
                double c = s.Value(i + bk.Score / Step, n - bk.K) - s.Value(i + k.Score / Step, n - k.K);
                if (c > 1e-9)
                {
                    Add(keepCost, (n, Dice.Fmt(roll.Opts[^1].Code), Dice.Fmt(k.Code), Dice.Fmt(bk.Code)), q, c, t);
                    total += q * c;
                }
                int i2 = i + k.Score / Step, n2 = n == k.K ? 6 : n - k.K, t2 = i2 * Step;
                if (i2 >= s.N) continue;
                bool banks = t2 >= minBank && simple.Bank(t2, n2);
                double mine = banks ? t2 : s.R[i2, n2];
                c = s.W[i2, n2] - mine;
                if (c > 1e-9)
                {
                    Add(bankCost, (n2, banks ? "rules bank, perfect play rolls" : "rules roll, perfect play banks"), q, c, t2);
                    total += q * c;
                }
                if (!banks) reach[i2, n2] += q;
            }
        }
    }
    static string Rng(int lo, int hi) => lo == hi ? $"{lo}" : $"{lo}-{hi}";
    Say($"Perfect play {F(s.TurnEv)} pts/turn. Summed cost of every difference: {F(total)}\n");
    Say("KEEP differences (rolling n dice; 'scoring' = every scoring die)  -- per 1000 turns: how often, points lost");
    var csv = new StringBuilder("kind,dice,scoring,rulesKeep,perfectKeep,turnLo,turnHi,per1000,ptsPer1000\n");
    foreach (var ((n, all, mine, perfect), e) in keepCost.OrderByDescending(kv => kv.Value.Cost))
    {
        csv.AppendLine($"keep,{n},{all},{mine},{perfect},{e.Lo},{e.Hi},{F(1000 * e.P, "F3")},{F(1000 * e.Cost, "F3")}");
        if (keepCost.Values.Count(v => v.Cost > e.Cost) < 25)
            Say($"  {n} dice, scoring {all,-12} rules keep {mine,-10} perfect keeps {perfect,-10} turn total {Rng(e.Lo, e.Hi),9}   {F(1000 * e.P, "F1"),6}x  {F(1000 * e.Cost, "F1"),7} pts");
    }
    Say($"  ... {keepCost.Count} keep patterns, {F(1000 * keepCost.Values.Sum(v => v.Cost), "F1")} pts per 1000 turns in all");
    Say("\nBANK differences (n = dice you'd roll next)");
    foreach (var ((n, what), e) in bankCost.OrderByDescending(kv => kv.Value.Cost))
    {
        Say($"  {n} dice: {what,-32} at {Rng(e.Lo, e.Hi),11}   {F(1000 * e.P, "F1"),6}x  {F(1000 * e.Cost, "F1"),7} pts");
        csv.AppendLine($"bank,{n},,{what},,{e.Lo},{e.Hi},{F(1000 * e.P, "F3")},{F(1000 * e.Cost, "F3")}");
    }
    Say($"  {F(1000 * bankCost.Values.Sum(v => v.Cost), "F1")} pts per 1000 turns in all");
    File.WriteAllText($"results/diff_{variant}.csv", csv.ToString());
}

// Dump the optimal policy in readable form, to find simple patterns.
void Keeps()
{
    var s = Solve();
    Say($"Expected points per turn (optimal): {F(s.TurnEv)}");
    Say("\nBanking: smallest turn total at which banking is optimal, by dice left to roll");
    for (int n = 1; n <= 6; n++)
    {
        var ts = Enumerable.Range(1, 799).Select(i => i * Solver.Step);
        int first = ts.First(t => s.ShouldBank(t, n));
        var gaps = ts.Where(t => t > first && !s.ShouldBank(t, n)).Take(5);
        Say($"  {n} dice: bank at >= {first}   (rolls on above that at: {string.Join(", ", gaps)})");
    }
    Say("\nRolls where perfect play keeps less than every scoring die (turn totals 0..3000)");
    var csv = new StringBuilder("dice,roll,keep,insteadOf,turnTotals\n");
    for (int n = 1; n <= 6; n++)
    {
        var patterns = new Dictionary<(string, string, string), int>();
        foreach (var roll in std.Rolls[n])
        {
            if (roll.Opts.Length == 0) continue;
            for (int t = 0; t <= 3000; t += Solver.Step)
            {
                var k = s.BestKeep(t, n, roll.Opts);
                if (k.Code == roll.Opts[^1].Code) continue;
                var key = (Dice.Fmt(roll.Code), Dice.Fmt(k.Code), Dice.Fmt(roll.Opts[^1].Code));
                patterns[key] = patterns.GetValueOrDefault(key) + 1;
            }
        }
        Say($"-- {n} dice: {patterns.Count} rolls where you keep less than everything (top 15)");
        foreach (var ((r, k, all), cnt) in patterns.OrderByDescending(kv => kv.Value))
        {
            csv.AppendLine($"{n},{r},{k},{all},{cnt}");
            if (patterns.Values.Count(v => v > cnt) < 15)
                Say($"   roll {r,-12} keep {k,-10} (not {all,-10})  at {cnt}/61 turn totals");
        }
    }
    File.WriteAllText($"results/keeps_{variant}.csv", csv.ToString());
}

void Tests()
{
    void Check(bool ok, string what) { if (!ok) failures++; Say($"{(ok ? "ok  " : "FAIL")} {what}"); }
    int S(params int[] d) => std.FullScore(Dice.Of(d));
    Check(S(1) == 100 && S(5) == 50 && S(2) == -1, "singles");
    Check(S(1, 1, 1) == 1000 && S(2, 2, 2) == 200 && S(6, 6, 6) == 600, "three of a kind");
    Check(S(1, 1, 1, 1) == 1100, "three 1s + a 1 beats a flat 1000 for four of a kind");
    Check(S(4, 4, 4, 4) == 1000 && S(4, 4, 4, 4, 4) == 2000 && S(4, 4, 4, 4, 4, 4) == 3000, "four/five/six of a kind");
    Check(S(1, 2, 3, 4, 5, 6) == 1500 && S(2, 2, 3, 3, 6, 6) == 1500 && S(2, 2, 2, 2, 6, 6) == 1500
          && S(2, 2, 2, 3, 3, 3) == 2500, "six-dice specials");
    Check(S(1, 5, 2) == -1, "every kept die must score");

    // Well-known chances of scoring nothing with n dice under these rules.
    double[] known = [0, 2 / 3.0, 4 / 9.0, 60 / 216.0, 204 / 1296.0, 600 / 7776.0, 1080 / 46656.0];
    for (int n = 1; n <= 6; n++)
    {
        double got = std.Rolls[n].Where(r => r.Opts.Length == 0).Sum(r => r.P);
        Check(Math.Abs(got - known[n]) < 1e-12, $"chance of a Farkle with {n} dice = {F(got, "F6")}");
    }

    foreach (int mb in new[] { 0, 500 })
    {
        var s = new Solver(std, Cap, mb);
        double viaPolicy = Solver.TurnValue(new Optimal(s), std, Cap, mb);
        Check(Math.Abs(viaPolicy - s.TurnEv) < 1e-6, $"min {mb}: evaluating the optimal policy gives the solver's value ({F(s.TurnEv, "F4")})");
        Check(Solver.TurnValue(Strategies.SimpleFor(mb), std, Cap, mb) <= s.TurnEv, $"min {mb}: simple rules do not beat optimal");
        // The solver only considers the highest-scoring keep for each number of dice kept.
        // That is safe only if a state's value never drops as the turn total rises; check it directly.
        bool mono = true;
        for (int n = 1; n <= 6; n++) for (int i = 0; i < s.N; i++) mono &= s.W[i + 1, n] >= s.W[i, n] - 1e-9;
        Check(mono, $"min {mb}: more points never hurt (every state)");
        var (mean, se) = Sim.TurnStats(new Optimal(s), std, 400_000, 3, mb);
        Check(Math.Abs(mean - s.TurnEv) < 4 * se, $"min {mb}: 400k simulated turns {F(mean)} +/- {F(2 * se)} match");
    }
    double c30 = new Solver(std, 30000, 500).TurnEv, c50 = new Solver(std, 50000, 500).TurnEv;
    Check(Math.Abs(c30 - c50) < 1e-4, $"cap 30,000 and 50,000 agree ({F(c30, "F4")} vs {F(c50, "F4")})");
}

// Playing to win: exact two-player game to 10,000, banking points that depend on both scores.
void EndgameMode()
{
    var t0 = Stopwatch.StartNew();
    var e = new Endgame(std, 10000, minBank);
    Say($"Solved every score pair in {F(t0.Elapsed.TotalSeconds, "F1")}s");
    Say($"First player wins {F(100 * e.P[0, 0], "F2")}% when both play to win");
    Say($"(cap check: letting a turn run 9,000 past the target instead of 6,000 gives {F(100 * new Endgame(std, 10000, minBank, 9000).P[0, 0], "F4")}%)");
    var toWin = new Endgame.ToWin(e);
    var csv = new StringBuilder("me,opp,dice,bankAt\n");
    int T = e.T;
    for (int a = 0; a < T; a++)
        for (int b = 0; b < T; b++)
        {
            var at = toWin.At(a * Endgame.Step, b * Endgame.Step);
            for (int n = 1; n <= 6; n++)
            {
                int first = Enumerable.Range(e.MinSteps, 400).Select(i => i * Endgame.Step).FirstOrDefault(t => at.Bank(t, n));
                csv.AppendLine($"{a * Endgame.Step},{b * Endgame.Step},{n},{first}");
            }
        }
    File.WriteAllText($"results/endgame_{variant}.csv", csv.ToString());

    Section("Head to head, exact (seats alternate)");
    foreach (var (x, y) in new (IGamePolicy, IGamePolicy)[] {
        (toWin, toWin), (toWin, new ScoreBlind(new Optimal(Solve()))), (toWin, new ScoreBlind(simple)),
        (new ScoreBlind(simple), new ScoreBlind(new Optimal(Solve()))) })
    {
        var (w, _, _) = e.Match(x, y);
        Say($"  {x.Name,-24} beats {y.Name,-24} {F(100 * w, "F2")}%");
    }
}

// Tune simple score-aware rules on top of the simple rules, scored exactly against the plain simple rules.
void EndRules()
{
    var t0 = Stopwatch.StartNew();
    var e = new Endgame(std, 10000, minBank);
    Say($"Solved every score pair in {F(t0.Elapsed.TotalSeconds, "F1")}s");
    var basis = new ScoreBlind(simple);
    double Score(int closeAt, int closeBig, int chaseAt, double f4, double f56)
    {
        var t = Stopwatch.StartNew();
        var r = new EndgameRules("endgame rules", simple, closeAt, closeBig, chaseAt, f4, f56);
        double w = e.Match(r, basis).Win;
        Say($"  close {closeAt,5} big {closeBig,5} | chase {chaseAt,5} x{F(f4)} x{F(f56)}  ->  {F(100 * w, "F3")}%  ({F(t.Elapsed.TotalSeconds, "F1")}s)");
        return w;
    }
    // Coordinate search from a start point; "off" values: closeAt 99999, chaseAt 99999.
    var best = (c: 99999, b: 500, h: 99999, f4: 0.0, f56: 0.0);
    double bw = Score(best.c, best.b, best.h, best.f4, best.f56);
    for (int round = 0; round < 2; round++)
    {
        foreach (var c in new[] { 7000, 8000, 8500, 9000, 9500, 99999 }) Try(best with { c = c });
        foreach (var b in new[] { 500, 1000, 1500, 2000 }) Try(best with { b = b });
        foreach (var h in new[] { 6000, 7000, 8000, 8500, 9000, 9500, 99999 }) Try(best with { h = h, f4 = best.f4 == 0 ? 0.75 : best.f4 });
        foreach (var f4 in new[] { 0.0, 0.5, 0.6, 0.75, 0.9, 1.0 }) Try(best with { f4 = f4 });
        foreach (var f56 in new[] { 0.0, 0.75, 1.0, 1.25, 1.5 }) Try(best with { f56 = f56 });
    }
    void Try((int c, int b, int h, double f4, double f56) x)
    {
        if (x == best) return;
        double w = Score(x.c, x.b, x.h, x.f4, x.f56);
        if (w > bw + 1e-6) { bw = w; best = x; Say($"    new best {F(100 * bw, "F3")}%"); }
    }
    Section("Best simple endgame rules");
    Say($"  close {best.c} big {best.b} | chase {best.h} x{F(best.f4)} x{F(best.f56)}");
    var rules = new EndgameRules("endgame rules", simple, best.c, best.b, best.h, best.f4, best.f56);
    foreach (var (x, y) in new (IGamePolicy, IGamePolicy)[] { (rules, basis), (new Endgame.ToWin(e), rules), (new Endgame.ToWin(e), basis) })
        Say($"  {x.Name,-24} beats {y.Name,-24} {F(100 * e.Match(x, y).Win, "F3")}%");
}

// How many win-% points playing to win adds over the simple rules for one turn, by score.
void EndGain()
{
    var e = new Endgame(std, 10000, minBank);
    var tw = new Endgame.ToWin(e);
    int[] g = { 0, 1000, 2000, 3000, 4000, 5000, 6000, 7000, 8000, 8500, 9000, 9500, 9900 };
    var gain = new double[g.Length, g.Length];
    Parallel.For(0, g.Length * g.Length, k =>
    {
        int a = g[k / g.Length], b = g[k % g.Length];
        gain[k / g.Length, k % g.Length] = 100 * (e.P[a / 50, b / 50] - e.OneTurn(simple, a / 50, b / 50));
    });
    Say("win-% points gained by playing to win instead of the simple rules, this turn only (rows me, cols opponent)");
    Say("me-opp " + string.Concat(g.Select(b => $"{b,6}")));
    for (int i = 0; i < g.Length; i++) Say($"{g[i],6} " + string.Concat(Enumerable.Range(0, g.Length).Select(j => $"{F(gain[i, j]),6}")));
    Say("");
    Say("win % at the start of your turn (rows me, cols opponent)");
    for (int i = 0; i < g.Length; i++) Say($"{g[i],6} " + string.Concat(Enumerable.Range(0, g.Length).Select(j => $"{F(100 * e.P[g[i] / 50, g[j] / 50], "F0"),6}")));
}

// Score-based rule changes in games of 2-5 players: one seat changes, everyone else plays the simple rules.
void Mp(long games)
{
    var basis = new ScoreBlind(simple);
    var check = Multi.Edge(new EndgameRules("x", simple, 7000, 500, 99999, 0, 0), basis, 2, std, games, 11, minBank);
    Say($"Check against the exact 2-player result for \"close at 7,000\" (48.685%, last turns played perfectly there): {F(100 * check.Win, "F2")}% +- {F(100 * check.Se, "F2")}");
    Section($"Banking earlier with 5 dice (rule 4 says 3100): points per turn, and win-% points in 4-player games");
    foreach (var at in new[] { 1500, 2000, 2500, 3000, 3100, 4000 })
    {
        var bank = (int?[])Strategies.SimpleBank.Clone(); bank[5] = at;
        var r = new ThresholdRules($"5 dice: bank at {at}", bank, simple.ThrowbackDice, simple.ThrowbackUnder, simple.ThrowbackTurn, simple.FirstRollUnder);
        var (w, g, se) = Multi.Edge(new ScoreBlind(r), basis, 4, std, games, 7, minBank);
        Say($"  {r.Name,-22} {F(Exact(r))} points per turn   4 players: {(g >= 0 ? "+" : "")}{F(100 * g)} +- {F(100 * se)}");
    }
    var tries = new List<ScoreRules>();
    foreach (var m in new[] { 250, 500, 1000, 1500, 2000, 3000 }) tries.Add(new($"cross 10,000 by {m}+", simple, margin: m));
    foreach (var c in new[] { 8000, 9000, 9500 }) tries.Add(new($"leading at {c}+: bank 1-4 dice at the min", simple, closeAt: c));
    foreach (var c in new[] { 8000, 9000 })
        foreach (var f in new[] { 0.5, 1.0 })
            tries.Add(new($"leader at {c}+: 1-4 dice, turn >= {F(f, "0.#")} x gap", simple, chaseAt: c, chase: f));
    var csv = new StringBuilder("players,rule,win,gain,se\n");
    for (int k = 2; k <= 5; k++)
    {
        Section($"{k} players (fair share {F(100.0 / k, "F1")}%), {games:N0} paired games per rule");
        foreach (var r in tries)
        {
            var (w, g, se) = Multi.Edge(r, basis, k, std, games, (ulong)(100 + k), minBank);
            Say($"  {r.Name,-42} wins {F(100 * w)}%   {(g >= 0 ? "+" : "")}{F(100 * g)} +- {F(100 * se)} points");
            csv.AppendLine($"{k},{r.Name},{w},{g},{se}");
        }
    }
    File.WriteAllText($"results/mp_{variant}.csv", csv.ToString());
}

// What it costs to bank earlier than rule 4 with 5 (or 5 and 6) dice: points per turn and win % at 2-5 players.
void BankAt(long games)
{
    var basis = new ScoreBlind(simple);
    var csv = new StringBuilder("dice,bankAt,pointsPerTurn,players,win,gain,se\n");
    Say($"One player banks earlier with big hands; everyone else plays the 4 rules. {games:N0} paired games per cell.");
    Say($"{"",-26}{"points/turn",12}{"2 players",18}{"3 players",18}{"4 players",18}{"5 players",18}");
    foreach (var six in new[] { false, true })
        foreach (var at in new[] { 3100, 3000, 2500, 2000, 1500 })
        {
            if (six && at == 3100) continue;
            var bank = (int?[])Strategies.SimpleBank.Clone(); bank[5] = at; if (six) bank[6] = at;
            string name = at == 3100 ? "4 rules (5 dice at 3100)" : $"{(six ? "5-6" : "5")} dice: bank at {at}";
            var r = new ThresholdRules(name, bank, simple.ThrowbackDice, simple.ThrowbackUnder, simple.ThrowbackTurn, simple.FirstRollUnder);
            var line = $"{name,-26}{F(Exact(r)),12}";
            for (int k = 2; k <= 5; k++)
            {
                var (w, g, se) = Multi.Edge(new ScoreBlind(r), basis, k, std, games, (ulong)(200 + k), minBank);
                line += $"{F(100 * w),9}% ({(g >= 0 ? "+" : "")}{F(100 * g)})";
                csv.AppendLine($"{(six ? "5-6" : "5")},{at},{Exact(r)},{k},{w},{g},{se}");
            }
            Say(line);
        }
    Say("(in brackets: win-% points versus playing the 4 rules in that seat; about +-0.1 at this many games)");
    File.WriteAllText($"results/bankat_{variant}.csv", csv.ToString());
}

// Chance a turn ends with nothing banked: under a strategy, and the least possible (play only to reach minBank).
void Reach()
{
    const int Top = 30000 / Solver.Step;
    // Forward pass of a strategy: probability mass over (turn total, dice to roll).
    (double Farkle, double[] Banked) Run(IPolicy p)
    {
        var mass = new double[Top + 61, 7];
        var banked = new double[Top + 61];
        double farkle = 0;
        mass[0, 6] = 1;
        for (int i = 0; i < mass.GetLength(0); i++)
            for (int n = 1; n <= 6; n++)
            {
                double m = mass[i, n];
                if (m == 0) continue;
                int t = i * Solver.Step;
                if (i >= Top || (t > 0 && t >= minBank && p.Bank(t, n))) { banked[i] += m; continue; }
                foreach (var r in std.Rolls[n])
                {
                    if (r.Opts.Length == 0) { farkle += m * r.P; continue; }
                    var k = p.Choose(t, n, r.Code, r.Opts);
                    mass[i + k.Score / Solver.Step, n == k.K ? 6 : n - k.K] += m * r.P;
                }
            }
        return (farkle, banked);
    }
    // Best chance to reach at least `goal` points in a turn (keep rolling until you get there).
    double BestReach(int goal)
    {
        int g = goal / Solver.Step;
        var v = new double[g + 1, 7];
        for (int i = g; i >= 0; i--)
            for (int n = 1; n <= 6; n++)
            {
                if (i == g) { v[i, n] = 1; continue; }
                double s = 0;
                foreach (var r in std.Rolls[n])
                    if (r.Opts.Length > 0)
                        s += r.P * r.Opts.Max(o => v[Math.Min(g, i + o.Score / Solver.Step), n == o.K ? 6 : n - o.K]);
                v[i, n] = s;
            }
        return v[0, 6];
    }
    foreach (var p in new IPolicy[] { simple, new Optimal(Solve()), folk })
    {
        var (f, b) = Run(p);
        Say($"  {p.Name,-28} turn ends in a Farkle (nothing banked): {F(100 * f, "F1")}%   banks 1000+: {F(100 * b.Skip(1000 / Solver.Step).Sum(), "F1")}%");
    }
    foreach (var goal in new[] { 300, 500, 1000, 2000 })
        Say($"  best possible chance to reach {goal,5} in one turn: {F(100 * BestReach(goal), "F1")}%  (so at least {F(100 - 100 * BestReach(goal), "F1")}% of turns can't)");
}
