# Spec 0011 — Sertleştirme paketi (B-11, B-14…B-19, B-21, B-23)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0011-plan.md`
- Self-critique: done

## Intent
Önceki spec'lerin ertelediği küçük güvenlik, dayanıklılık ve test borçları yeni özellik eklemeden kapanır. Başarı: listedeki
backlog maddeleri silinir ve her biri bir testle korunur. Kapsam dışı: B-13 (ters vekil, dağıtım spec'i) ve ürün kararı bekleyen B-1…B-7.

## Requirements
- R-1 (B-11): API'ye hiç ulaşılamazsa hata ekranı boş kod yerine bağlantı sorunu olduğunu söyler.
- R-2 (B-14): Günde bir kez, süresi dolmuş yenileme anahtarları ve kilit süresinden eski giriş sayaçları silinir; etkin oturum ve
  süren kilit etkilenmez. Yeniden kullanım tespiti zincir ömrü boyunca çalışmaya devam eder.
- R-3 (B-15): Kilit yalnız gerçekten başarısız denemelerle oluşur; sonuçlanmamış denemeler hatalı sayılmaz, ama eşzamanlı deneme
  sınırı da delinmez: kilit açılmadan 5'ten fazla parola denenemez. Kilit süresi dolunca açılma olayı, paralel isteklerde de bir kez kaydedilir.
- R-4 (B-16): Tarayıcı depolaması engelliyken oturum açık sekmede 15 dakikadan uzun sürer.
- R-5 (B-17, B-18, B-19): Kapanış adımının iptal edilmediği, yenileme ve çıkışın giriş sınırına sayılmadığı ve S-2
  düğme ekindeki bölünmez boşluk testle korunur.
- R-6 (B-21): Bozuk JSON ya da kimlik taşıyan istek her ortamda 400 ve hata koduyla yanıtlanır, iç ayrıntı içermez.
- R-7 (B-23): Teklif ve revizyon formunda tutardaki nokta yalnız doğru yerdeyse (üçlü gruplar) binlik ayırıcı sayılır; başka her
  noktalı yazım alan hatası alır, sessizce başka bir tutara dönüşmez.

## User experience
- **Flow:** yeni akış yok; yalnız hata ekranının metni değişir.
- **States:** S-1 hata ekranı, sunucuya ulaşılamadı
- **Design reference:** Claude artifact "Şirket Karnesi — v1 kalan ekranlar", sabit sürüm `1798230006-5feb`:
  https://claude.ai/artifact/ALmoKqpHprz87UYKGmh9F4 — artboard'lar bu spec'in numarası ve S-n adıyla başlar. Mockup'taki veriler örnektir.
- **Accessibility:** görünür etiketler; hatalı alan geçersiz işaretli ve hata metni alana bağlı; durum
  yalnız renkle verilmez; pencere kapanınca odak açan düğmeye döner; dokunma hedefi en az 44 px;
  1024 px genişlikte sayfa yatay kaymaz.

## Constraints & out of scope
- Approvals: spec, plan, triage ve ship kararları Mehmet Oya'nın 2026-12-25 tarihli kalıcı talimatıyla (listedeki feature'lar
  bitene kadar sormadan önerilen seçenek uygulanır) kaydedilir; tek tek okunarak verilmiş onay değildir.
- Sensitive area: Kimlik ve yetki, Para
- Out of scope: B-13, B-1…B-7.

## Acceptance criteria
- [ ] AC-1 — Yanıt gövdesiz 502 ya da ağ hatasında "Sunucuya ulaşılamadı" metni görünür, boş destek kodu görünmez (S-1).
- [ ] AC-2 — Temizlik süresi dolmuş yenileme anahtarını ve eski sayacı siler; geçerli anahtar, süren kilit ve
  süresi dolmamış zincirin kullanılmış anahtarları kalır, yeniden kullanım tespiti temizlikten sonra da çalışır.
- [ ] AC-3 — 4 hatalı deneme ve sonuçlanmamış paralel denemeler kilit oluşturmaz; 5 hatalı deneme oluşturur; 20 paralel
  yanlış denemede en çok 5'inin parolası denenir; paralel doğru girişler kilitli yanıtı almaz; doğru ve yanlış girişler
  karışık geldiğinde de sınır aşılmaz; açılma olayı paralel istekte de bir kez yazılır.
- [ ] AC-4 — Depolama hata verirken erişim anahtarı dolunca sekmedeki oturum yenilenir; açılışta güvenli varsayılan değişmez.
- [ ] AC-5 — B-17, B-18 ve B-19'daki üç davranışın testi vardır ve davranış bozulunca kırmızı olur.
- [ ] AC-6 — Production ve Development'ta bozuk JSON ve geçersiz kimlik 400 ProblemDetails ve `code` döner, iç ayrıntı yoktur.
- [ ] AC-7 — Teklif ve revizyon formunda "1.5", "120000.50" ve "1.00.000" alan hatası alır ve istek gitmez; "120.000" ve
  "120000" 120.000 TL olarak kaydedilir.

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
