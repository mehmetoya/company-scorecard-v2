# Spec 0014 — Bağımsız adımlarda token kuralları (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0014-plan.md`
- Self-critique: done
- Sensitive area: none
- Source: proje sahibinin 2026-12-27 kararı (token maliyeti ölçümü, 0001–0012)
- Design: none — arayüz değişmez

## Intent
Bağımsız denetim adımları (plan denetimi, REVIEW, VERIFY) aynı kaliteyle daha az token harcar. Bugün düzeltme turundan sonraki
VERIFY'ın neyi yeniden kanıtlayacağı yazılı değildir ve harcanan token elle ölçülür. Bu iş üç kuralı yazılı hale getirir.

## Changed behavior
- [ ] CB-1 — Düzeltme turundan sonraki VERIFY yalnız düzeltmenin etkilediği kriterleri yeniden kanıtlar. Etkilenip etkilenmediği
  kesin olmayan kriter etkilenmiş sayılır.
- [ ] CB-2 — Her VERIFY turunun kriter ↔ kanıt tablosu plana yazılır. Her satır kanıtın hangi commit'te üretildiğini gösterir;
  yeniden kanıtlanmayan satır, düzeltmenin onu neden etkilemediğini de söyler.
- [ ] CB-3 — Bağımsız denetçi uzun günlükleri ve komut çıktılarını önce sonuç ve hata satırlarından okur, gerekirse gerisine bakar.
  Spec, plan ve diff her zaman baştan sona okunur.
- [ ] CB-4 — Her spec'in karnesinde (mini spec dahil) plan denetimi, REVIEW ve VERIFY için tur başına token sayısı yer alır.
  Ölçülemeyen değer "ölçülmedi" yazılır, tahmin edilmez.

## Preserved behavior
- [ ] PB-1 — İlk VERIFY bütün kriterleri kanıtlar. SHIP için her kriterin kanıtı ve son commit için geçerli tam `CHECK GREEN` gerekir.
- [ ] PB-2 — Hassas alanda her düzeltme turu yeniden REVIEW görür (yalnız belge değişen tur dışında) ve her kriter kod bilerek
  bozularak kanıtlanır. CB-1 burada da geçerlidir: etkilenen kriter yeniden bozularak kanıtlanır.
- [ ] PB-3 — `scripts/status`, `scripts/gate` ve `scripts/doctor` bugünkü kararları verir: plandaki kanıt tablosu bulgu sayılmaz,
  yayınlanmış spec'ler ve eski planlar uyarı üretmez.

## Out of scope
- Model seçimi kuralı ve Codex: bu projede Codex kurulu değildir, kural bugünkü yerinde kalır. Codex kullanılırsa ayrı iş açılır.
- Hassas alanda plan ve REVIEW için Fable kullanmak (reddedildi).
- Token sayısını kendiliğinden toplayan bir betik ve ana oturumun maliyeti.
- Yayınlanmış spec'lerin karnelerini geriye dönük doldurmak.

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-*
- [ ] Spec moved to `specs/done/` (immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 0 |
| Review findings: real / noise / deferred | 0 / 0 / 0 (plan denetimi: 7 / 0 / 0, hepsi Low ya da Info) |
| Regressions introduced | 0 |
| Bugs escaped to production | henüz bilinmiyor |
| Tokens per round: plan check / REVIEW / VERIFY | plan check 138k · REVIEW+VERIFY 131k |
