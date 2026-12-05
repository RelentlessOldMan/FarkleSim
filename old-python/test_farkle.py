"""Sanity checks. Run: python -m pytest test_farkle.py  (or just python test_farkle.py)"""
from farkle.scoring import STANDARD, all_rolls, full_score, keep_options
from farkle.sim import turn_stats
from farkle.solver import Solver, evaluate
from farkle.strategies import SIMPLE, Optimal


def c(*dice):
    counts = [0] * 6
    for d in dice:
        counts[d - 1] += 1
    return tuple(counts)


def test_scores():
    S = lambda *d: full_score(STANDARD, c(*d))
    assert S(1) == 100 and S(5) == 50 and S(2) is None
    assert S(1, 1, 1) == 1000 and S(2, 2, 2) == 200 and S(6, 6, 6) == 600
    assert S(1, 1, 1, 1) == 1100  # three 1s + a 1 beats flat 1000 for four of a kind
    assert S(4, 4, 4, 4) == 1000 and S(4, 4, 4, 4, 4) == 2000 and S(4, 4, 4, 4, 4, 4) == 3000
    assert S(1, 2, 3, 4, 5, 6) == 1500
    assert S(2, 2, 3, 3, 6, 6) == 1500
    assert S(2, 2, 2, 2, 6, 6) == 1500
    assert S(2, 2, 2, 3, 3, 3) == 2500
    assert S(1, 5, 2) is None  # every kept die must score


def test_farkle_odds():
    # Well-known chances of scoring nothing with n dice under these rules.
    known = {1: 2 / 3, 2: 4 / 9, 3: 60 / 216, 4: 204 / 1296, 5: 600 / 7776, 6: 1080 / 46656}
    for n, want in known.items():
        got = sum(p for roll, p in all_rolls(n) if not keep_options(STANDARD, roll))
        assert abs(got - want) < 1e-12, (n, got, want)


def test_optimal_is_best_and_matches_policy_evaluation():
    s = Solver(cap=30000)
    assert abs(evaluate(Optimal(s), cap=30000)[0][6] - s.turn_ev()) < 1e-6
    assert evaluate(SIMPLE, cap=30000)[0][6] <= s.turn_ev()


def test_more_points_never_hurt():
    # The solver only considers the highest-scoring keep for each number of dice kept.
    # That is safe only if a state's value never drops as the turn total rises; check it directly.
    for min_bank in (0, 500):
        s = Solver(cap=30000, min_bank=min_bank)
        for n in range(1, 7):
            for i in range(s.N):
                assert s.W[i + 1][n] >= s.W[i][n] - 1e-9, (min_bank, n, i)


def test_simulation_matches_exact():
    s = Solver(cap=30000)
    mean, se = turn_stats(Optimal(s), 40_000, seed=3)
    assert abs(mean - s.turn_ev()) < 4 * se


if __name__ == "__main__":
    for name, fn in list(globals().items()):
        if name.startswith("test_"):
            fn()
            print("ok", name)
