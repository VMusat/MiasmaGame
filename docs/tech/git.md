# Git and GitHub

## Version

- Git for Windows 2.56.1 (`winget upgrade Git.Git`).
- Remote: `origin` = https://github.com/VMusat/MiasmaGame, branch `main`.
- **Object format: SHA-256** (the GitHub repository was created as SHA-256, so the local one was converted on 2026-12-20). Check with `git rev-parse --show-object-format`.

## How we use it

- Small commits, English messages, Co-Authored-By trailer.
- Line endings: `.gitattributes` (`* text=auto eol=lf`, CRLF for `.ps1` and `.sln`).
- Commit Godot's `*.uid` files; ignore `.godot/`, `bin/`, `obj/`, `captures/`, `gdunit4_testadapter_v5/`.
- Pushing needs Valentin's go-ahead (CLAUDE.md).

## Known pitfalls

| Symptom | Cause | Fix |
|---|---|---|
| `git push`: *the receiving end does not support this repository's hash algorithm* | Local SHA-1 repo, remote SHA-256 | Convert: `git fast-export --all` → new repo `git init --object-format=sha256` → `git fast-import` → replace `.git` (done 2026-12-20; old copy in `E:\MiasmaGame-git-sha1-backup`) |
| Cannot rename `.git` on Windows | VS Code (or another tool) holds the folder open | Close it, or copy over with `robocopy /MIR` |
| `dotnet build` fails: *SourceRoot.RevisionId … is not a valid commit hash* | SourceLink does not accept SHA-256 IDs | `EnableSourceLink=false` and `EnableSourceControlManagerQueries=false` in `Directory.Build.props` |
| Tools that only understand SHA-1 | SHA-256 support is still new in some tools | Note here any tool that breaks |

## Sources

- https://git-scm.com/docs/hash-function-transition
