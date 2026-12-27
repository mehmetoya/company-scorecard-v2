# Git

> Bootstrap'ta ayarlandı (2026-12-20). Varsayılan branch: `main`.

## Branching
- `feature/<spec-no>-<short-name>` — **no branch without a spec.** Also for CHANGE-lane mini-specs.
- Refactors: `refactor/<spec-no>-<short-name>` (mini-spec with Changed behavior = none).
- Fixes: `fix/<report-id>-<short-name>` (bug fixes carry a report, not a spec number);
  incidents: `incident/<date>-<short-name>`; trivial changes: `trivial/<short-name>` (see below).
- Bootstrap: `chore/bootstrap` — the bootstrap output (`workflows/bootstrap.md`), merged like
  any branch.

## Commits
- Scope'lar modül adlarıdır: `quotes`, `jobs`, `expenses`, `targets`, `scorecard`, `public`,
  `tenancy`, `identity`, `import`, `digest`, `web`, `infra`.
- Conventional Commits, with a plan reference: `feat(catalog): paging endpoint [plan 0001/3]`.
  Review fixes name their fix round instead of the step:
  `fix(catalog): empty page size [plan 0001/fix-2]` — the reviewer counts rounds from these
  (R-06 after round 3).
- Agent commits follow the same standard: the agent writes the message, the human approves it
  through the gate before the commit, not one by one — an approved plan covers its
  `[plan NNNN/n]` and `[plan NNNN/fix-k]` commits, the ship approval the ship commit. Every
  message stays visible in the branch and the PR. Lite and strict alike.
- Only `./scripts/check`'s own exit code gates a commit or a push. Never pipe its output into
  another command in the chain that decides it: in `./scripts/check | grep … && git commit` the
  chain takes grep's exit code, so a red check commits. Keep the output aside and gate on check
  alone: `./scripts/check > check.log 2>&1 && git commit …` (then show `check.log`).
- Commit named paths only: `git commit -- <paths>`, never `git add -A`, `git add .` or
  `commit -a`. Another session or tool may have written or staged files in the same tree.

## Spec and ADR numbers
- A new spec or ADR number comes from `./scripts/number spec|adr`, never from "the highest + 1"
  on your branch: two people branching from the same `main` would both take it. The script
  reserves the number as the tag `spec/NNNN` or `adr/NNNN` on the shared remote (any git host);
  the server refuses a tag that exists, so a number is given out once.
- The tags are reservations: never deleted (an abandoned number stays a gap), never moved, never
  pushed with `--tags`. CI does not run for them: `.github/workflows/check.yml` ignores `spec/**`
  and `adr/**`; on another host, exclude those tags from the pipeline the same way (`docs/ci/`).
- Offline, `--offline` takes a local number without reserving it. doctor's number check (CI,
  against the pull request's target) catches a collision; it sees the target as it was when CI
  last ran, so require branches to be up to date before merge where the host offers it. doctor
  reads the target from GitHub, GitLab, Bitbucket and Azure DevOps, else compares with the remote's
  default branch; elsewhere set `ANEW_TARGET_REF` or run `./scripts/ci --base <target>`.

## Two jobs at once (worktrees)
Kuralın tek yeri burasıdır; nedeni ADR 0003'tedir. Kural bütün işler içindir.

- **Tek iş.** Tek iş de kendi worktree'sinde yapılır ve ek ayar istemez: ana klasörün `.env` dosyası olduğu gibi
  kopyalanır, README'deki kurulum, varsayılan portlar ve veritabanı geçerlidir. O sırada ana klasörde uygulama
  çalıştırılmaz. İşin migration'ı bu veritabanına işler; istenmiyorsa tek iş de tablodan yuva alır.
- **İkinci iş.** Sonradan açılan iş tablodan boş bir yuva alır; önceki varsayılanda kalabilir.
- **Sınır ve yer.** Aynı anda en çok iki iş açıktır. Her işin kendi spec'i, branch'i ve worktree'si vardır. Yeri:
  `../company-scorecard-v2-worktrees/<NNNN>-<ad>`.
- **Hata düzeltmesi ve küçük değişiklik.** Spec'i olmayan iş de worktree'de yapılır ve iki iş sınırına sayılır. Komutlarda
  `<NNNN>` yerine rapor numarası ya da kısa ad (küçük harfle), `feature/` yerine işin branch türü yazılır.
- **Ana klasör `main`'de kalır.** Orada dosya düzenlenmez, commit atılmaz; `main` yalnız `git pull --ff-only` ile
  ilerler. Worktree açma ve kapatma komutları oradan koşar.
- **Oturum başı.** `git worktree list`, sonra her worktree'nin içinde `./scripts/status` (yalnız bulunduğu ağacı okur).
- **Yönetim.** İki işi tek ana oturum yönetir. Builder ve reviewer her iş için ayrı ajandır; worktree'nin tam yolunu alır
  ve yalnız orada çalışır. Bir iş kapıda beklerken öbürü sürer. Proje sahibine giden her soru `Spec NNNN` ile başlar
  ve tek karar ister.
- **Çakışma denetimi.** İkinci işin BUILD'inden önce iki planın `## Files to change or add` listesi karşılaştırılır.
  Şunlardan biri varsa ikinci iş BUILD'e geçmez, birincisi `main`'e girene kadar plan aşamasında bekler:
  ortak kod dosyası, ortak hassas alan (`docs/domain.md`), iki işte birden migration. Yalnız belge ortaksa geçer.
- **Denetimin kaydı.** İlk karşılaştırma plan denetiminden önce yapılır ve ikinci planın Risks bölümüne yazılır.
  Sonraki her karşılaştırma (BUILD'den hemen önce, bir plana dosya eklenince) bir `A-<n>` satırıdır.
- **Birleştirme.** İşler `main`'e tek tek girer. Biri girince öbürü kendi worktree'sinde `git fetch origin`, sonra
  `git merge origin/main` koşar (yerel `main` geride kalmış olabilir); rebase yapılmaz. Son commit için
  yeni bir tam `CHECK GREEN` alınır. Elle çözülen kod çakışması bağımsız REVIEW görür.

| Yer | `COMPOSE_PROJECT_NAME` | `POSTGRES_PORT` | `API_PORT` | `WEB_PORT` |
|---|---|---|---|---|
| Ana klasör | `scorecard` (varsayılan) | 5432 | 5080 | 5173 |
| 1. iş | `scorecard-<NNNN>` | 5433 | 5081 | 5174 |
| 2. iş | `scorecard-<NNNN>` | 5434 | 5082 | 5175 |

**Açma** (ana klasörde; numara `./scripts/number spec` ile alınır, portlar tablodan). Son satır yalnız uygulama
çalıştırılacaksa gerekir: `.env` dosyasını baştan `600` izniyle oluşturur, var olanın üzerine yazmaz, değer göstermez.

```sh
NNNN=0016 AD=kisa-ad PG=5433 API=5081 WEB=5174
YOL="../company-scorecard-v2-worktrees/$NNNN-$AD"
git fetch origin
git worktree add --no-track -b "feature/$NNNN-$AD" "$YOL" origin/main
( umask 077; set -C; { sed "/^ConnectionStrings__Scorecard=/s/Port=[0-9]*/Port=$PG/" && printf '\nCOMPOSE_PROJECT_NAME=scorecard-%s\nPOSTGRES_PORT=%s\nAPI_PORT=%s\nWEB_PORT=%s\n' "$NNNN" "$PG" "$API" "$WEB"; } < .env > "$YOL/.env" )
```

Tek iş varsa son satırın yerine: `( umask 077; set -C; cat .env > "$YOL/.env" )`. İlk push: `git push -u origin <branch>`.

**Çalıştırma** (worktree'de; ilk ikisi kökte, üçüncüsü ayrı terminalde `web/` içinde, önce bir kez
`corepack pnpm install --frozen-lockfile`):

```sh
set -a; . ./.env; set +a; docker compose up -d --wait
dotnet run --project src/Scorecard.Api -- --urls "http://localhost:${API_PORT:-5080}"
set -a; . ../.env; set +a; corepack pnpm dev
```

- Bir terminal tek worktree'ye aittir. `.env` aktarılmazsa arayüz sessizce ana klasörün API'sine bağlanır.
- İki uygulama aynı tarayıcıda açılmaz, ayrı tarayıcı profili kullanılır: oturum çerezi porta göre ayrılmaz.
- Tam `./scripts/check` ve `./scripts/residue` aynı anda yalnız bir işte koşar; `--fast` serbesttir.

**Kapatma** (iş `main`'e girince, ana klasörde; `NNNN` ve `AD` o işinki). Önce o worktree'nin API ve arayüz süreçleri durdurulur.
Varsayılanla çalışan işin kendi veritabanı yoktur: komut ana veritabanına dokunmaz, yalnız worktree'yi kaldırır.

```sh
NNNN=0016 AD=kisa-ad
YOL="../company-scorecard-v2-worktrees/$NNNN-$AD"
git -C "$YOL" status --porcelain
DURUM=$(git -C "$YOL" status --porcelain) && [ -z "$DURUM" ] && docker compose -p "scorecard-$NNNN" down -v && git worktree remove "$YOL"
```

- Çıktı varsa dur, proje sahibine sor: son satır o durumda hiçbir şey silmez. `--force` kullanılmaz.
- `-p` her zaman yazılır: unutulursa komut ana klasörün veritabanını siler.

## CI
- One line on any host: `./scripts/ci` (doctor --strict, selftest, check), with full history and
  the target branch fetched. GitHub: `.github/workflows/check.yml`; GitLab, a pre-push hook, a
  container, no host: `docs/ci/README.md`.

## Branch protection
- Remote açıldığında `main` korumalıdır: merge için `./scripts/ci` yeşil ve branch güncel olmalıdır.

## Forbidden
- Direct commits to the default branch.
- Force push, history rewriting on shared branches. Undo = `git revert` (see recovery R-11).

## Trivial changes
<!-- Set at bootstrap. Applies only to requests the change-request triage rubric
     (workflows/change-request.md) classifies as TRIVIAL: no acceptance criterion changes, no shared code. -->
- Policy: **(1) PR + one reviewer, no spec** — seçildi (bootstrap 2026-12-20). Hassas alana
  (`docs/domain.md`) dokunan bir değişiklik TRIVIAL sayılmaz; re-triage edilir.
- Always: one narrow commit, `scripts/check` green. A second file or a new test means re-triage.

## Pull requests
- The gate list completed (`.github/pull_request_template.md`, or `docs/ship-checklist.md` on any
  host); `./scripts/ci` green in CI — with no host, `./scripts/ci --base <default branch>` green on
  the branch before the merge; squash-merge.
