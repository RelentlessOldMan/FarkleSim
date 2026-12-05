"""Where does perfect play differ from the simple rules, and what does each difference cost?

Plays the simple rules forward from the start of a turn and tracks exactly how likely every spot is.
At each spot where the rules choose differently from perfect play, the cost is
(value of the perfect choice) - (value of the rules' choice), both played perfectly afterwards.
Probability x cost, summed over all spots, equals the total gap exactly.

    python differences.py [--min-bank 500]
"""
import argparse
from collections import defaultdict

from farkle.scoring import STANDARD, fmt
from farkle.solver import STEP, Solver
from farkle.strategies import simple_rules

ap = argparse.ArgumentParser()
ap.add_argument("--min-bank", type=int, default=500)
args = ap.parse_args()
MIN = args.min_bank

s = Solver(STANDARD, cap=30000, min_bank=MIN)
rules = simple_rules(MIN)
reach = defaultdict(float)  # (i, n) -> probability that the rules roll n dice with turn total i*STEP
reach[(0, 6)] = 1.0
keep_cost = defaultdict(lambda: [0.0, 0.0, set()])  # key -> [prob, prob*cost, turn totals]
bank_cost = defaultdict(lambda: [0.0, 0.0, set()])
total = 0.0

for i in range(s.N):
    t = i * STEP
    for n in range(1, 7):
        p = reach.get((i, n), 0.0)
        if p < 1e-15:
            continue
        for roll, pr, opts in s.rolls[n]:
            if not opts:
                continue
            q = p * pr
            k, sc, kc = rules.keep(t, n, roll, opts)
            bk, bsc, bkc = s.best_keep(t, n, roll)
            c = s.w(i + bsc // STEP, n - bk) - s.w(i + sc // STEP, n - k)
            if c > 1e-9:
                e = keep_cost[(n, fmt(opts[-1][2]), fmt(kc), fmt(bkc))]
                e[0] += q
                e[1] += q * c
                e[2].add(t)
                total += q * c
            i2, n2 = i + sc // STEP, (n - k) or 6
            t2 = i2 * STEP
            if i2 >= s.N:
                continue
            banks = t2 >= MIN and rules.bank(t2, n2)
            mine = t2 if banks else s.R[i2][n2]
            c = s.W[i2][n2] - mine
            if c > 1e-9:
                e = bank_cost[(n2, "rules bank, perfect play rolls" if banks else "rules roll, perfect play banks")]
                e[0] += q
                e[1] += q * c
                e[2].add(t2)
                total += q * c
            if not banks:
                reach[(i2, n2)] += q


def rng(ts):
    return f"{min(ts)}" if min(ts) == max(ts) else f"{min(ts)}-{max(ts)}"


best, gap = s.turn_ev(), None
print(f"Perfect play {best:.2f} pts/turn. Summed cost of every difference: {total:.2f}\n")
print("KEEP differences (rolling n dice; 'all' = every scoring die)  -- per 1000 turns: how often, points lost")
rows = sorted(keep_cost.items(), key=lambda kv: -kv[1][1])
for (n, allk, mine, perfect), (pr, cost, ts) in rows[:25]:
    print(f"  {n} dice, scoring {allk:12s} rules keep {mine:10s} perfect keeps {perfect:10s} "
          f"turn total {rng(ts):>9s}   {1000 * pr:6.1f}x  {1000 * cost:7.1f} pts")
print(f"  ... {len(rows)} keep patterns, {1000 * sum(v[1] for v in keep_cost.values()):.1f} pts per 1000 turns in all")
print("\nBANK differences (n = dice you'd roll next)")
for (n, what), (pr, cost, ts) in sorted(bank_cost.items(), key=lambda kv: -kv[1][1]):
    print(f"  {n} dice: {what:32s} at {rng(ts):>11s}   {1000 * pr:6.1f}x  {1000 * cost:7.1f} pts")
print(f"  {1000 * sum(v[1] for v in bank_cost.values()):.1f} pts per 1000 turns in all")
