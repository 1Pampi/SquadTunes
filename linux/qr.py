"""The smallest QR maker that fits our link: version 4, level L, byte mode, mask 0. Up to 78 characters."""
SIZE, MOST = 33, 78
DATA, CHECK = 80, 20


def _mul(a, b):
    z = 0
    for i in range(7, -1, -1):
        z = z << 1 ^ (z >> 7) * 0x11D
        z ^= (b >> i & 1) * a
    return z


def _check(data):
    """Reed-Solomon, so the code can be read even when part of it is hidden."""
    g, root = [0] * (CHECK - 1) + [1], 1
    for _ in range(CHECK):
        for j in range(CHECK):
            g[j] = _mul(g[j], root) ^ (g[j + 1] if j + 1 < CHECK else 0)
        root = _mul(root, 2)
    r = [0] * CHECK
    for d in data:
        f = d ^ r[0]
        r = [a ^ _mul(b, f) for a, b in zip(r[1:] + [0], g)]
    return r


def make(text):
    """Rows of "1" (dark) and "0"."""
    t = text.encode("ascii")
    if len(t) > MOST:
        raise ValueError("Too long")
    bits = int.from_bytes(bytes([len(t)]) + t, "big") << 4 | 4 << 8 * len(t) + 12
    data = list(bits.to_bytes(len(t) + 2, "big"))
    data += [0xEC, 0x11] * DATA
    data = data[:DATA]
    data += _check(data)
    on = {}

    def put(x, y, v):
        if 0 <= x < SIZE and 0 <= y < SIZE:
            on[x, y] = bool(v)

    for cx, cy in ((3, 3), (SIZE - 4, 3), (3, SIZE - 4)):
        for y in range(-4, 5):
            for x in range(-4, 5):
                put(cx + x, cy + y, max(abs(x), abs(y)) not in (2, 4))
    for y in range(-2, 3):
        for x in range(-2, 3):
            put(26 + x, 26 + y, max(abs(x), abs(y)) != 1)
    for i in range(8, SIZE - 8):
        put(i, 6, i % 2 == 0)
        put(6, i, i % 2 == 0)
    rem = 1 << 3  # level L, mask 0
    for _ in range(10):
        rem = rem << 1 ^ (rem >> 9) * 0x537
    form = (1 << 13 | rem) ^ 0x5412
    for i in range(15):
        b = form >> i & 1
        put(*((8, i) if i < 6 else (8, i + 1) if i < 8 else (7, 8) if i == 8 else (14 - i, 8)), b)
        put(*((SIZE - 1 - i, 8) if i < 8 else (8, SIZE - 15 + i)), b)
    put(8, SIZE - 8, True)

    bit = 0
    for right in range(SIZE - 1, 0, -2):
        right -= right <= 6
        for v in range(SIZE):
            for x in (right, right - 1):
                y = v if right + 1 & 2 else SIZE - 1 - v
                if (x, y) not in on:
                    b = bit < len(data) * 8 and data[bit >> 3] >> 7 - (bit & 7) & 1
                    bit += 1
                    on[x, y] = bool(b) ^ ((x + y) % 2 == 0)
    return ["".join("1" if on[x, y] else "0" for x in range(SIZE)) for y in range(SIZE)]
