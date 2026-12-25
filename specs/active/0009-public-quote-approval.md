# Spec 0009 — Public teklif onayı

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0009-plan.md`
- Self-critique: done

## Intent
Müşteri teklifi e-posta zinciri yerine bir bağlantıdan görüp onaylasın; onay doğrudan işi açsın. Bu,
ürünün internete açık tek yüzeyidir. Kapsam dışı: e-imza, müşterinin reddetmesi ya da yorum yazması,
bağlantının ürün içinden e-postayla gönderilmesi.

## Requirements
- R-1: Sahip ve teklifin sorumlusu Satış, GÖNDERİLDİ durumundaki ve süresi geçmemiş teklif için bağlantı
  oluşturur. Bağlantı 256 bit rastgele anahtar taşır, yalnız oluşturulduğu anda gösterilir, 21 gün geçerlidir. Yeni bağlantı
  eskisini geçersiz kılar; bağlantı iptal de edilir. Sistem anahtarın yalnız özetini saklar.
- R-2: Bağlantıyı açan kişi girişsiz olarak kurum adını, teklif numarası ve başlığını, gönderilmiş son
  revizyonun no, tutar, kapsam notu ve geçerliliğini görür; iç bilgi (sorumlu, geçmiş revizyonlar, başka teklif) görmez.
- R-3: Onaylamak için ad soyad yazılır, tutar ve revizyon özeti yeniden gösterilir ve "sipariş teyididir, e-imza
  değildir" metni görünür (BR-16). Onay, kullanıcının gördüğü revizyon için geçerlidir; teklif bu arada
  değiştiyse onay alınmaz ve güncel hali gösterilir.
- R-4: Onay teklifi KAZANILDI yapar ve işi açar (0005'in varsayılan dağıtımı), tek işlemde ve bir kez. Sonrasında sayfa
  onaylandığını, kimin ve ne zaman onayladığını salt okunur gösterir.
- R-5: REVİZYONDA teklifte sayfa son gönderilen revizyonu gösterir ama onay kapalıdır ("teklif güncelleniyor").
  Geçerliliği geçmiş ya da kurumca kapatılmış teklifte de onay kapalıdır ve nedeni yazar.
- R-6: Bilinmeyen, süresi dolmuş ve iptal edilmiş anahtar aynı "Bağlantı geçersiz ya da süresi dolmuş"
  yanıtını alır.
- R-7: Onay kaydı (revizyon, tutar, ad, zaman, IP) değiştirilemez ve silinemez (BR-10). Görüntüleme ve onay
  EventLog'a zaman ve IP ile yazılır. Anahtar hiçbir log, iz ya da olay kaydında açık görünmez.
- R-8: Sınırlar yapılandırmadan: IP başına dakikada 20 istek, anahtar başına günde 200 istek, anahtar başına saatte 5
  onay denemesi; aşımda 429 ve Retry-After.

## User experience
- **Flow:** Teklif ayrıntısı → "Onay bağlantısı oluştur" → kopyala → müşteri açar → "Teklifi onayla" → ad ve özet →
  onaylandı. Kurumda teklif KAZANILDI ve iş açılmış görünür.
- **States:** S-1 bağlantı oluşturuldu (bir kez gösterilir, kopyala) · S-2 etkin bağlantı (son geçerlilik, iptal) · S-3
  müşteri sayfası · S-4 onay adımı · S-5 onaylandı (salt okunur) · S-6 bağlantı geçersiz · S-7 onay kapalı
  (güncelleniyor / süresi geçti / kapandı) · S-8 çok fazla istek. Müşteri sayfası telefonda da okunur (390 px).
- **Design reference:** Claude artifact "Şirket Karnesi — v1 kalan ekranlar", sabit sürüm `1798230006-5feb`:
  https://claude.ai/artifact/ALmoKqpHprz87UYKGmh9F4 — artboard'lar bu spec'in numarası ve S-n adıyla başlar. Mockup'taki veriler örnektir.
- **Accessibility:** görünür etiketler; hatalı alan geçersiz işaretli ve hata metni alana bağlı; durum
  yalnız renkle verilmez; pencere kapanınca odak açan düğmeye döner; dokunma hedefi en az 44 px;
  1024 px genişlikte sayfa yatay kaymaz.

## Constraints & out of scope
- Approvals: spec, plan, triage ve ship kararları Mehmet Oya'nın 2026-12-25 tarihli kalıcı talimatıyla (listedeki feature'lar
  bitene kadar sormadan önerilen seçenek uygulanır) kaydedilir; tek tek okunarak verilmiş onay değildir.
- Sensitive area: Public teklif onayı, Kiracı izolasyonu, Para
- Hukuk görüşü (B-6) pilot öncesi alınır; bu spec BR-16 metniyle ilerler.
- Out of scope: e-imza, ret/yorum, e-postayla gönderim, PDF, çok dilli sayfa.

## Acceptance criteria
- [ ] AC-1 — Sahip ve sorumlu Satış GÖNDERİLDİ teklife bağlantı oluşturur; TASLAK, kapalı ve süresi geçmiş teklifte reddedilir; Finans
  yetkisizdir; başka Satış ve başka kurum "bulunamadı" alır; veritabanında anahtar değil özeti durur (S-1).
- [ ] AC-2 — Bağlantı 21 gün dolana kadar çalışır, dolunca çalışmaz; yenisi oluşturulunca ve iptalde eskisi çalışmaz;
  bilinmeyen, dolmuş ve iptal edilmiş anahtarların yanıtı aynıdır (S-2, S-6).
- [ ] AC-3 — Müşteri sayfası yalnız R-2'deki alanları alır; yanıtta iç bilgi yoktur (S-3).
- [ ] AC-4 — Onayda ad zorunludur (en çok 200), BR-16 metni ve özet görünür; onay teklifi KAZANILDI yapar, tek iş açar; ikinci ve
  paralel onay ikinci iş açmaz (S-4, S-5).
- [ ] AC-5 — Sayfa R0'ı gösterirken R1 gönderilirse R0 onayı reddedilir ve R1 gösterilir; REVİZYONDA, süresi
  geçmiş ve kapanmış teklifte onay kapalıdır (S-7).
- [ ] AC-6 — Onay kaydı veritabanında değiştirilemez ve silinemez; görüntüleme ve onay IP ve zamanla EventLog'dadır.
- [ ] AC-7 — Üç sınırın her biri aşılınca 429 ve Retry-After döner, S-8 görünür; sınır yapılandırmadan değişir.
- [ ] AC-8 — Anahtar API loglarında, izlerde ve EventLog'da yer almaz; public yanıtlar `Referrer-Policy: no-referrer` ve
  `Cache-Control: no-store` taşır.
- [ ] AC-9 — Bir kurumun anahtarı yalnız kendi teklifini açar; public modül iç kimlik tiplerine bağımlı değildir (mimari test).
- [ ] AC-10 — Müşteri sayfası 390 px'te yatay kaymaz, klavyeyle onaylanır.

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
