"""Creates a git repository with many commits for measuring: python scripts/make-big-repository.py <new folder> [commits]"""
import os
import subprocess
import sys

folder, count = sys.argv[1], int(sys.argv[2]) if len(sys.argv) > 2 else 150_000
os.makedirs(folder)
subprocess.run(["git", "init", "-q", "-b", "main", folder], check=True)
lines = []


def commit(mark, branch, parents, text):
    who = f"Author {mark % 40} <author{mark % 40}@example.com>"
    lines.append(f"commit refs/heads/{branch}\nmark :{mark}\ncommitter {who} {1_300_000_000 + mark * 1000} +0000\n")
    lines.append(f"data {len(text)}\n{text}\n")
    for word, parent in zip(["from", "merge"], parents):
        lines.append(f"{word} :{parent}\n")
    lines.append(f"M 100644 inline file{mark % 500}.txt\ndata {len(str(mark))}\n{mark}\n")


# Every tenth commit merges a side branch of three commits that began four commits earlier.
main, mark = [], 0
while mark < count:
    mark += 1
    commit(mark, "main", main[-1:], f"Change number {mark} of the main branch")
    main.append(mark)
    if len(main) % 6 == 0:
        parent = main[-3]
        for i in range(3):
            mark += 1
            commit(mark, f"side{mark // 10 % 5}", [parent], f"Work {i} on a side branch")
            parent = mark
        mark += 1
        commit(mark, "main", [main[-1], parent], "Merge a side branch")
        main.append(mark)
subprocess.run(["git", "-C", folder, "fast-import", "--quiet", "--force"], input="".join(lines).encode(), check=True)
subprocess.run(["git", "-C", folder, "reset", "-q", "--hard"], check=True)
