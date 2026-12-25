"""Does this computer's memory keep what is written in it? Run: python scripts/memcheck.py (one minute, 1.5 GB).

Uses nothing of the project. Six processes write a known pattern and read it back; any difference is the machine's fault.
Made on 2026-12-25, when crashes in programs that had nothing in common turned out to be faulty memory (docs/risks.md).
No fault here is not a proof: MemTest86 from a USB stick, for hours, is.
"""
import hashlib
import subprocess
import sys
import time

SECONDS, BLOCKS, SIZE = 45, 256, 1 << 20


def part(seed: int) -> int:
    end = time.time() + SECONDS
    pattern = hashlib.shake_256(bytes([seed, 7])).digest(SIZE)
    memory = [bytearray(pattern) for _ in range(BLOCKS)]
    faults = 0
    while time.time() < end:
        for i in range(BLOCKS):
            if memory[i] != pattern:
                faults += 1
                k = next((k for k in range(SIZE) if memory[i][k] != pattern[k]), None)
                if k is not None and faults <= 5:
                    print(f"FAULT part {seed}, block {i}, byte {k:#x}: {pattern[k]:08b} became {memory[i][k]:08b}", flush=True)
            memory[i] = bytearray(pattern)
    return min(faults, 100)


if __name__ == "__main__":
    if len(sys.argv) > 1:
        sys.exit(part(int(sys.argv[1])))
    parts = [subprocess.Popen([sys.executable, __file__, str(k)]) for k in range(1, 7)]
    total = sum(p.wait() for p in parts)
    print(f"{total} faults. " + ("The memory of this computer is NOT reliable." if total else "Nothing found in this minute."))
    sys.exit(1 if total else 0)
