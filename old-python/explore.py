"""Dump the optimal policy in human-readable form, to find the simple patterns."""
import sys
import time
from collections import Counter

from farkle.scoring import RULESETS, fmt, keep_options
from farkle.solver import Solver

rules = RULESETS[sys.argv[1] if len(sys.argv) > 1 else "standard"]
t0 = time.time()
s = Solver(rules)
print(f"rules={rules.name}  solved in {time.time() - t0:.1f}s")
print(f"Expected points per turn (optimal): {s.turn_ev():.2f}")
for cap in (30000,):
    print(f"  cap {cap}: {Solver(rules, cap=cap).turn_ev():.4f}  (cap-sensitivity check)")

print("\nBanking: smallest turn total at which banking is optimal, by dice left to roll")
for n in range(1, 7):
    bank = [t for t in range(50, 40000, 50) if s.should_bank(t, n)]
    first = bank[0] if bank else None
    gaps = [t for t in range(first or 0, 40000, 50) if not s.should_bank(t, n)] if first else []
    print(f"  {n} dice: bank at >= {first}   (non-bank points above that: {gaps[:5]})")

print("\nKeep decisions that are NOT 'keep every scoring die' (t=0 .. 3000)")
for n in range(1, 7):
    patterns = Counter()
    for roll, _p, _ in s.rolls[n]:
        opts = keep_options(rules, roll)
        if not opts:
            continue
        for t in range(0, 3001, 50):
            k, sc, kc = s.best_keep(t, n, roll)
            maxk = opts[-1]
            if kc != maxk[2]:
                patterns[(fmt(roll), fmt(kc), fmt(maxk[2]))] += 1
    print(f"-- {n} dice: {len(patterns)} rolls where you keep less than everything")
    for (r, kc, mk), cnt in sorted(patterns.items(), key=lambda x: -x[1])[:400]:
        print(f"   roll {r:12s} keep {kc:10s} (not {mk:10s})  at {cnt}/61 turn totals")
