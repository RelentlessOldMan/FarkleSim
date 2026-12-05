"""Farkle scoring.

Dice rolls are represented as count tuples: counts[f-1] = how many dice show face f.
A set of kept dice is legal only if EVERY kept die is part of a scoring combination.
"""
from dataclasses import dataclass
from functools import lru_cache
from itertools import product
from math import factorial


@dataclass(frozen=True)
class Rules:
    name: str
    single_1: int = 100
    single_5: int = 50
    # n-of-a-kind: "fixed" -> four/five/six are flat values; "doubling" -> each extra die doubles three-of-a-kind
    kind_mode: str = "fixed"
    four_kind: int = 1000
    five_kind: int = 2000
    six_kind: int = 3000
    straight: int = 1500        # 1-2-3-4-5-6 in one roll (0 = not scored)
    three_pairs: int = 1500     # 0 = not scored
    four_plus_pair: int = 1500  # 0 = not scored
    two_triplets: int = 2500    # 0 = not scored

    def three_kind(self, face):
        return 1000 if face == 1 else 100 * face

    def n_kind(self, face, n):
        if n == 3:
            return self.three_kind(face)
        if self.kind_mode == "doubling":
            return self.three_kind(face) * 2 ** (n - 3)
        return {4: self.four_kind, 5: self.five_kind, 6: self.six_kind}[n]


# The most common modern rule set (the one printed with most commercial Farkle sets).
STANDARD = Rules("standard")
# Older "doubling" variant: 4/5/6 of a kind = 2x/4x/8x three of a kind, straight 1000, three pairs 750.
CLASSIC = Rules("classic", kind_mode="doubling", straight=1000, three_pairs=750,
                four_plus_pair=0, two_triplets=0)
RULESETS = {r.name: r for r in (STANDARD, CLASSIC)}


@lru_cache(maxsize=None)
def full_score(rules: Rules, counts: tuple):
    """Best score using ALL of these dice (as one keep from one roll), or None if some die can't score."""
    total = sum(counts)
    if total == 0:
        return 0
    best = None
    if total == 6:
        specials = []
        if rules.straight and all(c == 1 for c in counts):
            specials.append(rules.straight)
        if rules.three_pairs and sorted(counts)[-3:] == [2, 2, 2]:
            specials.append(rules.three_pairs)
        if rules.four_plus_pair and sorted(counts)[-2:] == [2, 4]:
            specials.append(rules.four_plus_pair)
            if rules.three_pairs:  # 4+2 is also three pairs under most rules
                specials.append(rules.three_pairs)
        if rules.two_triplets and sorted(counts)[-2:] == [3, 3]:
            specials.append(rules.two_triplets)
        if specials:
            best = max(specials)
    # Every die of the lowest present face must belong to some group: branch on that group.
    f = next(i for i, c in enumerate(counts) if c)
    face = f + 1
    options = []
    if face == 1:
        options.append((1, rules.single_1))
    if face == 5:
        options.append((1, rules.single_5))
    for n in range(3, counts[f] + 1):
        options.append((n, rules.n_kind(face, n)))
    for used, pts in options:
        rest = list(counts)
        rest[f] -= used
        sub = full_score(rules, tuple(rest))
        if sub is not None and (best is None or pts + sub > best):
            best = pts + sub
    return best


def all_rolls(n):
    """All distinct outcomes of rolling n dice, with probabilities."""
    out = []
    for counts in product(range(n + 1), repeat=6):
        if sum(counts) != n:
            continue
        ways = factorial(n)
        for c in counts:
            ways //= factorial(c)
        out.append((counts, ways / 6 ** n))
    return out


@lru_cache(maxsize=None)
def keep_options(rules: Rules, roll: tuple):
    """For each number of dice kept, the best-scoring legal keep.

    Returns a tuple of (dice_kept, score, kept_counts), sorted by dice_kept. Empty tuple = Farkle.
    More points never hurt, so for a given number of dice kept only the highest score matters.
    """
    best = {}
    for keep in product(*(range(c + 1) for c in roll)):
        k = sum(keep)
        if k == 0:
            continue
        s = full_score(rules, keep)
        if s is not None and (k not in best or s > best[k][1]):
            best[k] = (k, s, keep)
    return tuple(best[k] for k in sorted(best))


def fmt(counts):
    """(1,0,0,0,2,0) -> '1 5 5'"""
    return " ".join(str(f + 1) for f, c in enumerate(counts) for _ in range(c)) or "-"
