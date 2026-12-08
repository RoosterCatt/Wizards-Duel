"""Packs the Linux build into a .tar.gz the program can run from: the program gets the run bit (0755),
which a file copied from Windows does not have. Standard library only.

python -I tools/linux/pack.py <program> <try-this.txt> <out.tar.gz> <folder name in the archive>
"""
import sys, tarfile, time

program, notes, out, folder = sys.argv[1:5]

def add(tar, path, name, mode):
    info = tar.gettarinfo(path, arcname=f"{folder}/{name}")
    info.mode = mode
    info.uid = info.gid = 0
    info.uname = info.gname = ""
    info.mtime = int(time.time())
    with open(path, "rb") as f:
        tar.addfile(info, f)

with tarfile.open(out, "w:gz") as tar:
    add(tar, program, "WizardsDuelGL", 0o755)
    add(tar, notes, "TRY-THIS.txt", 0o644)
print(out)
