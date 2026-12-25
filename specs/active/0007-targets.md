# Spec 0007 — Hedef: aylık, çeyrek ve yıl

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0007-plan.md`
- Self-critique: done

## Intent
"Hedefin neresindeyiz" sorusu Excel'siz cevaplansın: Sahip ay ay tahsilat hedefi koyar, karne hedefi
gerçekleşmeyle yan yana gösterir ve hedefin sonradan nasıl değiştiği görülür. Kapsam dışı: başka metrik (B-3).

## Requirements
- R-1: Sahip, seçili mali yılın 12 ayına tahsil edilen gelir hedefi girer: kuruşsuz tam sayı, 0 ya da
  büyük; boş ay "hedef yok" demektir ve 0'dan farklıdır. Geçmiş ay da düzeltilebilir (BR-14).
- R-2: Çeyrek ve yıl hedefi ay hedeflerinin toplamıdır (BR-7), mali yıl başlangıcına göre.
- R-3: Sahip isteğe bağlı olarak çeyrek hedefini elle girer; ayların toplamından farklıysa fark uyarı
  olarak görünür, kayıt engellenmez. Karne her zaman ayların toplamını kullanır.
- R-4: Her değişiklik kim, ne zaman, eski ve yeni değerle tarihçeye yazılır ve ekranda en yeni üstte
  görünür. Değişmeyen değer tarihçe satırı üretmez.
- R-5: Yalnız Sahip görür ve yazar; diğer roller hedefi karnede okur.
- R-6: Aynı yılı iki kişi düzenlerse sonradan kaydeden "Hedefler bu arada değişti; sayfayı yenileyip
  tekrar deneyin." alır.
- R-7: Karnede çeyrek hedefi, gerçekleşme yüzdesi ve altı aylık seride hedef görünür.

## User experience
- **Flow:** Hedefler → yıl seç → ayları gir → toplamlar canlı güncellenir → Kaydet → tarihçe.
- **States:** S-1 yıl tablosu dolu · S-2 hiç hedef yok · S-3 çeyrek uyarısı · S-4 doğrulama hatası · S-5
  değişiklik tarihçesi · S-6 karnede hedef ve gerçekleşme · S-7 bu arada değişti
- **Design reference:** Claude artifact "Şirket Karnesi — v1 kalan ekranlar", sabit sürüm `1798230006-5feb`:
  https://claude.ai/artifact/ALmoKqpHprz87UYKGmh9F4 — artboard'lar bu spec'in numarası ve S-n adıyla başlar. Mockup'taki veriler örnektir.
- **Accessibility:** görünür etiketler; hatalı alan geçersiz işaretli ve hata metni alana bağlı; durum
  yalnız renkle verilmez; pencere kapanınca odak açan düğmeye döner; dokunma hedefi en az 44 px;
  1024 px genişlikte sayfa yatay kaymaz.

## Constraints & out of scope
- Approvals: spec, plan, triage ve ship kararları Mehmet Oya'nın 2026-12-25 tarihli kalıcı talimatıyla (listedeki feature'lar
  bitene kadar sormadan önerilen seçenek uygulanır) kaydedilir; tek tek okunarak verilmiş onay değildir.
- Sensitive area: Para, Kiracı izolasyonu
- Out of scope: ek metrikler (B-3), kişi/ekip hedefi, hedefi geçen yıldan kopyalama.

## Acceptance criteria
- [ ] AC-1 — Ay hedefleri kaydedilir ve geri okunur; -1, kuruşlu ve sayı olmayan değer reddedilir ve
  alanında görünür (S-4); 0 ve boş farklı saklanır.
- [ ] AC-2 — Çeyrek ve yıl toplamı ayların toplamıdır; mali yılı Nisan'da başlayan kurumda Q1 Nisan–Haziran'dır.
- [ ] AC-3 — Elle girilen çeyrek hedefi toplamdan 1 farklıysa uyarı fark tutarıyla görünür, eşitse
  görünmez; karne toplamı kullanır (S-3).
- [ ] AC-4 — 100'den 120'ye değişiklik kim, ne zaman, eski, yeni ile tarihçede görünür; değişmeyen aylar
  görünmez; tarihçe değiştirilemez (S-5).
- [ ] AC-5 — Satış, Finans ve Görüntüleyici Hedefler'i menüde görmez, isteği yetkisizdir; karnede hedefi görür.
- [ ] AC-6 — Başka kurumun hedefi görünmez ve değişmez; iki kurum aynı ayı bağımsız tutar.
- [ ] AC-7 — Eski sürümle ya da paralel kaydetmede biri kaydolur, diğeri R-6 mesajını alır (S-7).
- [ ] AC-8 — Karnede çeyrek hedefi ve yüzdesi doğrudur; hedef 0 ya da yoksa yüzde "—" görünür (S-6).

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
