"""Monte Carlo Farkle: actually roll dice, turn by turn and game by game."""
import random

from .scoring import STANDARD, keep_options


def roll_dice(rng, n):
    counts = [0] * 6
    for _ in range(n):
        counts[rng.randrange(6)] += 1
    return tuple(counts)


def play_turn(strategy, rng, rules=STANDARD, must_beat=None, min_bank=0):
    """Play one turn; returns points banked (0 on a Farkle).

    min_bank: a turn worth less than this can't be banked.
    must_beat: final-round turn - keep rolling until the turn total exceeds this, then bank.
    """
    t, n = 0, 6
    while True:
        roll = roll_dice(rng, n)
        opts = keep_options(rules, roll)
        if not opts:
            return 0
        if must_beat is not None and t + opts[-1][1] > must_beat:
            k, s, _ = opts[-1]  # taking everything wins right now
        else:
            k, s, _ = strategy.keep(t, n, roll, opts)
        t += s
        n = (n - k) or 6  # hot dice: all six come back
        if must_beat is not None:
            if t > must_beat and t >= min_bank:
                return t
        elif t >= min_bank and strategy.bank(t, n):
            return t


def play_game(a, b, rng, rules=STANDARD, target=10000, min_bank=0):
    """Two-player game to `target`. When someone reaches it, the other gets one last turn to beat it.
    Returns 0 if `a` wins, 1 if `b` wins. `a` always goes first (callers alternate seats)."""
    players, scores = (a, b), [0, 0]
    turn = 0
    while True:
        p = turn % 2
        scores[p] += play_turn(players[p], rng, rules, min_bank=min_bank)
        if scores[p] >= target:
            q = 1 - p
            scores[q] += play_turn(players[q], rng, rules, must_beat=scores[p] - scores[q],
                                    min_bank=min_bank)
            return q if scores[q] > scores[p] else p
        turn += 1


def turn_stats(strategy, turns, seed=1, rules=STANDARD, min_bank=0):
    rng = random.Random(seed)
    total = total_sq = 0
    for _ in range(turns):
        x = play_turn(strategy, rng, rules, min_bank=min_bank)
        total += x
        total_sq += x * x
    mean = total / turns
    var = total_sq / turns - mean * mean
    return mean, (var / turns) ** 0.5


def head_to_head(a, b, games, seed=2, rules=STANDARD, min_bank=0):
    """Win rate of a vs b, alternating who goes first. Returns (win_rate, standard_error)."""
    rng = random.Random(seed)
    wins = 0
    for g in range(games):
        if g % 2 == 0:
            wins += play_game(a, b, rng, rules, min_bank=min_bank) == 0
        else:
            wins += play_game(b, a, rng, rules, min_bank=min_bank) == 1
    p = wins / games
    return p, (p * (1 - p) / games) ** 0.5
