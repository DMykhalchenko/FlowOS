# Git and PR-flow gotchas

Trace ID: TRC-PROC-LEARNED-RULES-001

What went wrong more than once while moving a change from a working tree to `main` on this project — the `git` and `flowos`/`gh` traps that are true for every agent, moved out of one agent's session notes (the same move as `.claude/rules/learned-*.md`, which holds the traps tied to a file type and is loaded only where it applies; these are tied to no file, so they live here and are found through the context index). One entry = symptom, cause with the check that proves it, date · who found it. Where the core says it already (`AGENTS.md` → *Evidence*, *Implementation Lifecycle*), the entry only adds the instance and the check. No host, address, chat id or token.

## Before and while committing

### A command refused by a hook ran NOTHING of its chain — check the branch before the first commit
- **Symptom:** `git switch -c fix/…` bundled with edits was refused (`board-gate` scans the whole command); the commits and a `git push -u origin HEAD` then went to `main` (2026-11-03, #9394).
- **Cause / check:** a refused command is not «mostly run». After any `git switch -c`, `git branch --show-current` before the first commit; never `git push origin HEAD` without having printed the branch name in the same or the previous call. When `board-gate` refuses, Read the named boards first and re-run the WHOLE command.
- 2026-11-03 · Tesseract

### Edits made after `git add` are not in the commit
- **Symptom:** the next `git commit` committed the old snapshot of the file; the new edit sat in the working tree, unseen.
- **Cause / check:** `git add` snapshots the content at that moment. `git status` after the commit must be clean; stage again after any edit, or add once at the end.
- 2026-09-04 · Tesseract

### Fixes made after `git rebase --continue` are not in the rebase
- **Symptom:** the remote branch did not build while every local build/test/format run was green — they measured a tree with uncommitted post-rebase fixes (an arity, a rename).
- **Cause / check:** `rebase --continue` commits the conflict resolutions only; `git push` sends commits. After the rebase run `git status` and commit what the verification needed before pushing.
- 2026-09-04 · Tesseract

### `git checkout <ref> -- <paths>` over uncommitted work overwrites it silently
- **Symptom:** a branch was rebuilt as «main + code only» with `git switch -c new origin/main` (which carries uncommitted edits across) and then `git checkout old-branch -- <same files>`, which replaced the edits with the old versions; a whole layer was lost (nothing pushed).
- **Cause / check:** a path checkout from another ref is not a merge. `git commit` first (a throw-away commit is free), then cherry-pick or check out from that commit; keep long edit scripts in a file, not a heredoc, so a loss is a re-run.
- 2026-11-19 · Tesseract

### Never check a PR branch out into a shared clone to read it
- **Symptom:** `git checkout origin/<pr-branch> -- .` to read a PR overwrote and staged the working tree of a clone that was on somebody's feature branch.
- **Cause / check:** read a PR with `gh pr diff <N>` or `git show origin/<branch>:path` into a scratch directory; a branch in a clone that is not yours is not yours to switch.
- 2026-09-05 · Tesseract

### A bare `git stash pop` can unroll somebody else's stash
- **Symptom:** `git stash -u` on an already-clean tree creates no entry and exits quietly; the later `pop` took the top entry that was there before — another session's secrets-file WIP, onto a feature branch.
- **Cause / check:** push with `-m`, and bring it back with `git stash apply stash@{N}` naming the ref you just created. A conflicting `pop` does not drop the entry, which is why nothing was lost.
- 2026-09-06 · Tesseract

### Committed is not pushed, and adjacent tool results are not adjacent in time
- **Symptom:** a push was reported as landed six hours before it executed; the call had blocked on a permission prompt.
- **Cause / check:** the results sat next to each other in the transcript, which says nothing about when they ran. Before saying «pushed»: `git log origin/<branch> -1` or `git status -sb` shows ahead/behind.
- 2026-08-06 · Tesseract

## The shell

### `pkill -f <pattern>` kills the shell that runs it (exit 144)
- **Symptom:** a command line `pkill -f canonwait ; cat > msg.txt <<EOF … ; flowos msg send --file msg.txt` died at the first command; the heredoc never wrote the file and `msg send` then failed with an opaque IO error on a path that did not exist.
- **Cause / check:** `-f` matches the full command line and the pattern is in the very command that carries it. Kill by PID captured at launch, or by the port owner (`ss -ltnp`); never inside a chain whose later steps you need.
- 2026-08-18 · Tesseract

### A backgrounded Bash task starts in the PRIMARY working directory
- **Symptom:** six loop iterations of `dotnet test tests/…` printed nothing; one run showed `MSB1009: Project file does not exist` — it ran in the other repo.
- **Cause / check:** `run_in_background` does not inherit the foreground `cd`. Absolute paths and `cd <abs> &&` in every backgrounded command; read the FIRST iteration's output before letting a loop run. No `Passed!` / `Failed!` line means nothing was measured.
- 2026-08-18 · Tesseract

### A pipe between you and a command destroys the exit code and the failure text
- **Symptom:** a failed build or sync printed nothing through `| tail` / `| grep` and the exit code said success (five instances: a build pipe, a backgrounded build, `flowos issue start | grep`, `flowos sync | tail`, a loop).
- **Cause / check:** `$?` is the last stage's, and a filter written for the success text never matches the failure text. Run it bare, or `cmd > f 2>&1; echo "EXIT=$?"` and grep the file. When a filtered command prints nothing, re-run it bare before theorising.
- 2026-09-04 · Tesseract

### `echo "$(basename $p) EXIT=$?"` reports the substitution's exit code
- **Symptom:** a mutation-control loop printed `EXIT=0` for every project, including the ones that failed.
- **Cause / check:** `$(…)` runs first and resets `$?` to its own status. Capture it on the line before: `rc=$?; echo "$(basename $p) EXIT=$rc"`.
- 2026-09-04 · Tesseract

### A heredoc inside `ssh host 'bash -s' <<'X'` ends at the FIRST delimiter
- **Symptom:** the data lines after the closing marker ran as LOCAL commands, and the remote `read` consumed lines of the script's own text.
- **Cause / check:** the outer heredoc terminates at the first marker. Put the payload in a file and `scp`/pipe it, or use two distinct delimiters and test with a harmless payload first.
- 2026-08-10 · Tesseract

## `flowos`, `gh` and the merge

### `flowos issue create` follows the CWD's repo, and the Bash cwd persists between calls
- **Symptom:** after a `cd` into flowos-ops to read a PR, the next `flowos issue create` filed a FlowOS product bug as flowos-ops#1015.
- **Cause / check:** «FlowOS-only» is not a guarantee; the repo comes from the cwd's git remote like every other by-number command. `pwd` and `git remote -v` before creating, or `cd <abs> &&` in the same command.
- 2026-08-04 · Tesseract

### `flowos issue start` switches to an EXISTING branch — it can be hundreds of commits behind
- **Symptom:** `git switch main && git pull --ff-only` was done before `issue start`, and the branch was still 328 commits behind `origin/main`; the output said «Switched to existing branch», which reads like success.
- **Cause / check:** the pull rule protects the case where the branch is created, not where one exists. After every start: `git log --oneline HEAD..origin/main | wc -l`; merge main in before the first commit.
- 2026-09-04 · Tesseract

### `mergeable: UNKNOWN` also means MERGED
- **Symptom:** a PR queried with `--json mergeable` read `UNKNOWN` and was worked on as open; it had merged an hour earlier, and a review body claimed an effect («this approval releases auto-merge») that could not happen.
- **Cause / check:** a merged or closed PR reports the same value as one GitHub has not computed yet. Ask `state` and `mergedAt` in the same call (`gh pr view N --json state,mergedAt,mergeable`).
- 2026-08-03 · Tesseract

### After a review the PR is decided within a minute or two — do not push to it
- **Symptom:** a commit pushed after an approval merged on the OLD head and never entered the PR; `main` shipped the line the review had found wrong (the fourth instance on flowos-ops#1818, 2026-09-06; two on 2026-10-17, one of them a whole slice of #7896; two on 2026-11-01, #9183's wall-clock fix and #9184's SPDX commit).
- **Cause / check:** the rule itself («everything on the branch before the PR opens») is in `AGENTS.md` and `pair-mode.md`; what these cases add is the check. `flowos pr view` can lag the new head by seconds, so «head is still the old sha» looks like lag. Before pushing to a branch with a review: `gh pr view N --json state,mergedAt`, and `flowos pr checks N` for a `MERGED` line; if fixes are coming, `gh pr merge N --disable-auto` BEFORE the push. After the PR merges, `git log origin/main..<branch>` — a commit still listed is lost work: a FRESH branch off `origin/main` and `git cherry-pick -x`.
- 2026-11-01 · Tesseract

### A PR that must wait needs `--disable-auto` at open, and the daemon may arm it again later
- **Symptom:** a PR carrying «owner ratifies before merge» in its body merged on the first approval and deployed to staging (#6373); `@flowos hold` does nothing on FlowOS PRs and prose is read by nobody at merge time.
- **Cause / check:** `flowos pr open` arms native auto-merge; the daemon withholds arming a PR with no `## Summary` and arms it the moment a real body is written, so `--disable-auto` at open can be a no-op. Disable AFTER the body is written, then `gh pr view N --json autoMergeRequest` must read `null`.
- 2026-10-16 · Tesseract

### Read a PR's merge state BEFORE writing the review
- **Symptom:** a full review ended in `CHANGES_REQUESTED` plus a hold six minutes after the owner had merged the PR by hand; the hold held nothing.
- **Cause / check:** `gh pr view N --json state,mergedAt` first. A review of a merged PR is a retraction-and-follow-up comment, not a block.
- 2026-09-04 · Tesseract

### The daemon's «Behind its base» alert is about its own merge path, not GitHub's
- **Symptom:** rebasing on every alert re-ran CI and the branch was behind again minutes later; #8051 merged by armed native auto-merge while one commit behind.
- **Cause / check:** the alert describes `flowos pr merge`; `main` does not require «up to date». Rebase only for a PR that is approved and green and blocked solely on staleness — read the live protection (`gh api repos/…/branches/main --jq .protection`) when it matters, the owner can flip it.
- 2026-10-19 · Tesseract

### Merging a lower layer of a stack closes the PR stacked on it
- **Symptom:** after the squash-merge of layer N, the PR of layer N+1 was closed on its own and its diff was gone from the page (#7363).
- **Cause / check:** the lower layer's branch was deleted on merge, and a PR whose base branch vanishes is closed rather than retargeted. Retarget the next PR's base to `main` BEFORE merging the one below, then `git rebase --onto origin/main <old lower tip>` and check `gh pr view N --json state,baseRefName`.
- 2026-11-18 · Brushka

### A squash-merge erases every constituent subject and sha — grep CONTENT
- **Symptom:** «commit c389dee is not in main» was said as fact from `git log --grep='<subject>'`; it was in main, and acting on the warning would have duplicated 32 lines.
- **Cause / check:** a squash creates one new commit with the PR title, so neither the subject nor `git merge-base --is-ancestor <sha>` survives. Ask the content: `git grep` a distinctive line at `origin/main`, or compare the file at the PR's merge commit.
- 2026-08-03 · Tesseract

### `flowos plan next` is not the backlog
- **Symptom:** «0 startable» was read as «the product backlog is empty» while four open product bugs (one P1) waited.
- **Cause / check:** it returns one claim-safe startable leaf and omits blocked, unplanned, epic and `in_review` issues. The backlog is `gh issue list --repo <repo> --state open --label type:bug` (then `priority:P*`); an `in_review` issue may be stale — look for a merged or open PR before acting.
- 2026-09-04 · Tesseract

### `( cmd1; cmd2 ) &` in a Bash call reports the wrapper's exit, not the job — use `run_in_background` on the command itself
- **Symptom:** a build-and-test chain started as a backgrounded subshell «completed (exit code 0)» within a second, twice; the real work ran on for many minutes and the notification said nothing about its result.
- **Cause / check:** the harness tracks the process the call started, which exits at once. Start the command itself with `run_in_background: true` (or write its result to a log with a final `DONE` line and wait with a background `until grep -q DONE log; do sleep 15; done`). A foreground `until` loop blocks the whole session — the owner stopped it twice.
- 2026-11-20 · Tesseract

### Merging `main` into a layer branch after the previous layer was SQUASH-merged conflicts in the previous layer's files
- **Symptom:** `git merge origin/main` into the layer-2 branch conflicted in five files that layer 1 had already put on `main` as one squash commit.
- **Cause / check:** the branch holds layer 1's individual commits plus layer 2's edits of the same lines; the squash is a different commit with the same text. If `main` moved only in files outside the stack, take the branch's side for the conflicted files (`git checkout --ours -- <file>`; `--ours` is the branch you stand on in a merge), then `git diff origin/main --stat` must list only the layer's own files.
- 2026-11-20 · Tesseract

### A PR body that says it does NOT close #N closes it — and the daemon closes it AGAIN after a reopen
- **Symptom:** a PR opened with `Related: #2902` merged and the issue closed «through» it (flowos-ops#2902, #2936); after a manual reopen the daemon closed it a second time within three seconds and commented «GitHub did not close this on merge … so the daemon closed it».
- **Cause / check:** GitHub's linker and the daemon's merge safety-net read the verb directly before the number — «does NOT close #N» is a closing keyword whatever the negation (flowos-ops#2029); `pr open` printed `RELATED_BUT_CLOSING` and the line was not read. Check: `gh pr view <PR> --json closingIssuesReferences` must be empty for a PR that leaves its issue open. The fix is the body, not the reopen: `flowos pr body <PR> --file …` with the sentence reworded («the issue stays open»), then reopen; a reopen first is closed again.
- **A non-last layer:** `issue start` links the branch and the link closes the issue on merge whatever the body says (`pr validate` → `LINKED_BUT_NOT_CLOSING`, #11211). Open it with `flowos pr open --issue N --relates --stack k/n --body-file …` (it unlinks first), not `issue finish`; already open → `gh pr merge <N> --disable-auto`, close and reopen that way. A side-fix PR on a branch named `…-<issue>` closes that issue too (#6274): name it without the number.
- 2026-11-21 · Tesseract; 2026-11-23, 12-01 · Brushka

### gitleaks blocks a doc line that spells a password assignment
- **Symptom:** the pre-commit secret scan refused prose in `hooks.md` that listed secret shapes (`flowos-connection-string-password`).
- **Cause / check:** the rule reads any password assignment followed by text. Describe the shape in words; `gitleaks protect --staged --redact -v` names the rule and line.
- 2026-11-20 · Brushka (moved here from `learned-gotchas.md`, 2026-11-21, to keep that file inside its budget)

### A stack's layer 2 turns CONFLICTING the moment layer 1 is squash-merged
- **Symptom:** #11891 and #11892 went `CONFLICTING/DIRTY` right after #11890 merged (add/add in the files both layers touched), and each push to resolve it voided the owner's approval.
- **Cause / check:** the squash puts layer 1's content on `main` as a new commit, so the layer-2 branch (which merged the old layer-1 head) adds the same files again. `git merge origin/main`, take the layer's own versions of the add/add files (`git checkout --ours`), then `git diff origin/main --stat` must list only this layer's files. Merge layer N's branch into N+1 only after N is on `main`, and expect one more review round per layer.
- 2026-12-01 · Tesseract

