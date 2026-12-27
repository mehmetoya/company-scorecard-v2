# Spec 0015 — İki iş aynı anda, worktree ile (mini)

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0015-plan.md`
- Self-critique: done
- Sensitive area: none
- Source: proje sahibinin 2026-12-27 isteği (aynı anda iki iş, ANEW'de kalıcı kural)
- Design: none — arayüz değişmez

## Intent
Proje sahibi aynı anda iki iş yürütmek ister. Bugün işler tek çalışma klasöründe sırayla yapılır; ikinci iş, birincinin
onay ya da test beklediği sürede bile başlayamaz. Bu iş, her işe kendi worktree'sini veren düzeni kurar ve kuralını projenin
ANEW belgelerine yazar; böylece her yeni oturum aynı düzenle çalışır.

## Changed behavior
- [x] CB-1 — Aynı anda en çok iki iş açıktır. Her işin kendi spec'i, branch'i ve worktree'si vardır; worktree'ler proje klasörünün
  dışında, yanındaki `company-scorecard-v2-worktrees/<NNNN>-<ad>` klasöründedir. Ana klasör `main`'de kalır, orada iş yapılmaz.
- [x] CB-2 — İki işi tek ana oturum yönetir: kodu ve incelemeyi her iş için ayrı ajanlar kendi worktree'sinde yapar. Bir iş onay
  beklerken öbürü sürer. Proje sahibine giden her soru işin numarasını taşır ve tek karar ister.
- [x] CB-3 — İkinci işin BUILD'i başlamadan iki planın dosya listesi karşılaştırılır. Aynı kod dosyası, aynı hassas alan ya da iki
  işte birden veritabanı migration'ı varsa ikinci iş plan aşamasında bekler, birincisi `main`'e girince sürer.
- [x] CB-4 — İki worktree uygulamayı aynı anda çalıştırabilir: portları ve geliştirme veritabanları ayrıdır, birinin migration'ı ve
  verisi öbüründe görünmez. Tam `scripts/check` aynı anda yalnız bir işte koşar.
- [x] CB-5 — İşler `main`'e tek tek girer. Biri girince öbürü `main`'i kendi branch'ine merge eder (rebase yok) ve son commit için
  yeni bir tam `CHECK GREEN` alır. Merge'de kod çakışması elle çözüldüyse çözüm bağımsız REVIEW görür.
- [x] CB-6 — İş `main`'e girince worktree'si ve geliştirme veritabanı kaldırılır. Commit edilmemiş değişiklik taşıyan worktree
  silinmez, proje sahibine sorulur.
- [x] CB-7 — Kural tek yerde yazılıdır ve `AGENTS.md`'den bulunur; nedeni bir ADR'dedir. Yeni bir oturum sohbet geçmişi olmadan
  düzeni dosyalardan öğrenir.

## Preserved behavior
- [x] PB-1 — Tek iş yürütürken hiçbir ek ayar gerekmez: README'deki kurulum adımları, bugünkü portlar ve veritabanı aynı kalır.
- [x] PB-2 — Onay kapıları, bağımsız inceleme ve hassas alan kuralları her iş için bugünkü gibidir; `scripts/status`,
  `scripts/gate` ve `scripts/doctor` worktree içinde aynı kararları verir.
- [x] PB-3 — Yayınlanmış spec'ler ve `docs/decisions/anew/` kararları değişmez.

## Out of scope
- İkiden çok paralel iş.
- Worktree açıp kapatan ya da iki işin durumunu birleştiren yeni bir betik; `git worktree` ve `scripts/status` yeterlidir.
- Kuralı bir betikle zorlamak (ikinci BUILD'i kendiliğinden durdurmak). Kural yazılıdır, ana oturum uygular.
- Uzak ortamda ya da CI'da paralel çalışma; CI her pull request'i bugün de ayrı koşar.
- Hangi iki işin seçileceği.

## Definition of Done
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Criterion ↔ evidence table complete for CB-* **and** PB-*
- [x] Spec moved to `specs/done/` (immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 1 |
| Review findings: real / noise / deferred | 4 / 0 / 0 (plan denetimi: 12 / 0 / 0) |
| Regressions introduced | 0 |
| Bugs escaped to production | henüz bilinmiyor |
| Tokens per round: plan check / REVIEW / VERIFY | plan check 154k + 88k · REVIEW 112k · REVIEW+VERIFY 137k |
