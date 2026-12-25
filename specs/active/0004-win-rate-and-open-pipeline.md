# Spec 0004 — Kazanma oranı, karnede açık hat, sorumlu devri

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0004-plan.md`
- Self-critique: done

## Intent
GM hattın ne kadarının işe döndüğünü ve neden kaybedildiğini bilmek istiyor; karnedeki "Açık teklif
hattı" kutusu ise hâlâ sıfır gösteriyor. Bu spec kazanma oranını ve kayıp nedenlerini Teklif Hattı'nda
gösterir, karnedeki kutuyu gerçek tekliflerden doldurur ve Sahip'e teklifin sorumlusunu ekrandan
değiştirme yolu açar (backlog B-20). Kapsam dışı: oranın dönem seçimi, satışçı bazında karşılaştırma.

## Requirements
- R-1: Kazanma oranı = kazanılan / sonuçlanan teklif, son 12 ayda (bugün dahil, kurum saat diliminde
  bugünden 12 ay öncesinden sonra) kapanan teklifler üzerinden. Müşteriye hiç gönderilmeden
  vazgeçilen taslak sonuçlanmış sayılmaz: müşteri kararı içermez. Sonuçlanan yoksa oran "—" olur.
- R-2: Teklif Hattı'nda oran tam yüzdeye yuvarlanır (yarım yukarı), yanında "kazanılan / sonuçlanan"
  sayısı ve kaybedilenlerin nedenlere göre sayısı görünür. Satış yalnız kendi tekliflerinin oranını görür.
- R-3: Karnede "Açık teklif hattı" açık tekliflerin (TASLAK, GÖNDERİLDİ, REVİZYONDA) geçerli
  tutarlarının toplamını ve sayısını, kurumun tamamı için ve dört role de gösterir.
- R-4: Sahip seçili açık teklifte "Sorumluyu değiştir" ile kurumun Sahip ve Satış kullanıcılarından
  birini seçer. Liste yalnız Sahip'e açıktır; başka kurumun kullanıcısı listede yoktur.

## User experience
- **Flow:** Teklif Hattı → oran ve kayıp nedenleri özetin yanında; teklif seç → "Sorumluyu değiştir"
  → kişi seç → Kaydet → liste ve ayrıntı yeni sorumluyu gösterir. Karne → Açık teklif hattı kutusu.
- **States:** S-1 oran ve kayıp nedenleri · S-2 sonuçlanan teklif yok ("—") · S-3 sorumlu değiştirme
  penceresi · S-4 devir hatası (teklif bu arada değişti) · S-5 karnede açık hat dolu
- **Design reference:** Claude artifact "Şirket Karnesi — v1 kalan ekranlar", sabit sürüm `1798230006-5feb`:
  https://claude.ai/artifact/ALmoKqpHprz87UYKGmh9F4 — artboard'lar bu spec'in numarası ve S-n adıyla başlar. Mockup'taki veriler örnektir.
- **Accessibility:** görünür etiketler; hatalı alan geçersiz işaretli ve hata metni alana bağlı; durum
  yalnız renkle verilmez; pencere kapanınca odak açan düğmeye döner; dokunma hedefi en az 44 px;
  1024 px genişlikte sayfa yatay kaymaz.

## Constraints & out of scope
- Approvals: spec, plan, triage ve ship kararları Mehmet Oya'nın 2026-12-25 tarihli kalıcı talimatıyla (listedeki feature'lar
  bitene kadar sormadan önerilen seçenek uygulanır) kaydedilir; tek tek okunarak verilmiş onay değildir.
- Sensitive area: Kiracı izolasyonu, Para
- Out of scope: dönem seçimi, satışçı karşılaştırması, oranın karnede gösterimi.

## Acceptance criteria
- [ ] AC-1 — Son 12 ayda 3 kazanılan, 1 kaybedilen, 1 gönderilip vazgeçilen ve 1 hiç gönderilmemiş
  vazgeçilen teklif varken oran %60 ve "3 / 5" görünür; tam 12 ay önce bugün kapanan sayılmaz, bir gün
  sonrası sayılır; sonuçlanan yoksa "—" görünür (S-1, S-2).
- [ ] AC-2 — Kaybedilenler fiyat, rakip, zamanlama, diğer nedenlerine göre doğru sayılır; Satış yalnız
  kendi tekliflerinden hesaplanan oranı görür, Finans ve Sahip tümünü.
- [ ] AC-3 — Karnedeki açık hat toplamı ve sayısı Teklif Hattı'nın Sahip'e gösterdiğiyle aynıdır,
  kapanan teklif çıkar, Görüntüleyici de aynı toplamı görür (S-5).
- [ ] AC-4 — Sahip açık teklifi başka bir Satış ya da Sahip'e devreder; liste yalnız bu iki rolü ve
  yalnız kendi kurumunu içerir; Satış ve Finans ekranda düğmeyi görmez, listeyi isterse yetkisiz yanıtı alır (S-3).
- [ ] AC-5 — Teklif bu arada değiştiyse devir reddedilir ve mesaj pencerede görünür (S-4); pencere
  Esc/Vazgeç ile kapanınca odak düğmeye döner.
- [ ] AC-6 — Başka kurumun teklifleri orana, kayıp nedenlerine ve karnedeki hatta girmez.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise / deferred | |
| Regressions introduced | |
| Bugs escaped to production | |
