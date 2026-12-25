# Spec 0006 — Tahsilat ve geciken satırlar

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0006-plan.md`
- Self-critique: done

## Intent
Finans, beklenen paranın gelip gelmediğini gelir planının üstünde işaretlemek; GM geciken tahsilatı ve
çeyreğin gerçekleşmesini karnede görmek istiyor. Gerçekleşme yalnız buradan doğar (BR-6). Kapsam dışı:
fatura, banka eşleştirme, hatırlatma e-postası.

## Requirements
- R-1: Sahip ve Finans, AKTİF işin bekleyen satırını tahsil edildi işaretler: tahsil tarihi (bugün ya da
  öncesi, kurum saat diliminde), tutar (varsayılan satırın tamamı) ve isteğe bağlı not (en çok 500).
- R-2: Tutar satırdan küçükse satır bölünür (BR-13): tahsil edilen kısım TAHSIL_EDILDI olur, kalan aynı
  ayda ona bağlı yeni bir BEKLIYOR satırıdır. Satırdan büyük, 0 ya da negatif tutar reddedilir. Kuruş kabul edilir.
- R-3: Gerçekleşme, tahsil tarihinin ayına yazılır (nakit esası), satırın planlandığı aya değil.
- R-4: BEKLIYOR olup ayı kurum saat diliminde geçmiş satır GECİKTİ görünür; gecikme günü, planlanan ayın
  son gününden bugüne geçen gündür (BR-5; backlog B-10). İptal edilen işin satırı gecikmiş sayılmaz.
- R-5: Yanlış işaretleme geri alınır: satır yeniden BEKLIYOR olur, geçmiş ay da düzeltilebilir (BR-14).
  Bölünmüş satırlar birleştirilmez; toplam değişmez.
- R-6: Tahsilat ve geri alma EventLog'a tutar, tarih ve kişiyle yazılır.
- R-7: Tahsilat görünümü bütün işlerin satırlarını Geciken, Bu ay, Gelecek ve Tahsil edilen süzgeçleriyle listeler
  ve süzülen toplamı gösterir. Satış okur; Görüntüleyici görmez.
- R-8: Karnede çeyrek gerçekleşmesi, ay geliri, altı aylık seri ve geciken tahsilat listesi bu veriden dolar.

## User experience
- **Flow:** İşler → Tahsilat görünümü → Geciken → satırda "Tahsil edildi" → tarih/tutar/not → Kaydet →
  satır listeden çıkar. İş ayrıntısında aynı eylem ve "Geri al".
- **States:** S-1 geciken satırlar · S-2 süzgeçte satır yok · S-3 tahsilat penceresi, tam tutar · S-4
  kısmi tutar (kalan önizlemesi) · S-5 doğrulama hatası · S-6 iş ayrıntısında bölünmüş satırlar ve Geri al ·
  S-7 salt okunur (Satış) · S-8 karne gerçekleşme ve gecikenlerle
- **Design reference:** Claude artifact "Şirket Karnesi — v1 kalan ekranlar", sabit sürüm `1798230006-5feb`:
  https://claude.ai/artifact/ALmoKqpHprz87UYKGmh9F4 — artboard'lar bu spec'in numarası ve S-n adıyla başlar. Mockup'taki veriler örnektir.
- **Accessibility:** görünür etiketler; hatalı alan geçersiz işaretli ve hata metni alana bağlı; durum
  yalnız renkle verilmez; pencere kapanınca odak açan düğmeye döner; dokunma hedefi en az 44 px;
  1024 px genişlikte sayfa yatay kaymaz.

## Constraints & out of scope
- Approvals: spec, plan, triage ve ship kararları Mehmet Oya'nın 2026-12-25 tarihli kalıcı talimatıyla (listedeki feature'lar
  bitene kadar sormadan önerilen seçenek uygulanır) kaydedilir; tek tek okunarak verilmiş onay değildir.
- Sensitive area: Para, Kiracı izolasyonu
- Out of scope: fatura, banka eşleştirme, toplu işaretleme, bölünmüş satırları birleştirme, karne önbelleği.

## Acceptance criteria
- [ ] AC-1 — Finans satırı bugünün tarihiyle tahsil eder; satır TAHSIL_EDILDI olur; yarının tarihi, 501
  karakter not, satırdan 0,01 büyük, 0 ve negatif tutar reddedilir ve alanın yanında görünür (S-3, S-5).
- [ ] AC-2 — 10.000'lik satırdan 4.000,50 tahsil edilince 4.000,50 TAHSIL_EDILDI ve aynı ayda bağlı
  5.999,50 BEKLIYOR oluşur; işin plan toplamı değişmez (S-4, S-6).
- [ ] AC-3 — Ocak satırı 3 Şubat'ta tahsil edilirse gerçekleşme Şubat'a yazılır; karnenin çeyrek
  gerçekleşmesi, ay geliri ve serisi bunu gösterir (S-8).
- [ ] AC-4 — Kasım satırı 30 Kasım 23:59'da gecikmiş değildir, 1 Aralık 00:00'da (kurum saati) 1 gün
  gecikmiştir; karnedeki tutar, sayı ve gün aynıdır; iptal edilen işin satırı listede yoktur.
- [ ] AC-5 — Geri al satırı BEKLIYOR yapar ve gerçekleşmeden düşer, geçen ayın tahsilatında da çalışır;
  kapalı (TAMAMLANDI/İPTAL) işte tahsilat ve geri alma reddedilir.
- [ ] AC-6 — Aynı satırı iki kişi aynı anda tahsil ederse biri kaydolur, diğeri "iş bu arada değişti" alır;
  gerçekleşme iki kez yazılmaz.
- [ ] AC-7 — Sahip ve Finans tahsil eder; Satış yalnız okur (S-7); Görüntüleyici yetkisizdir; başka kurumun
  satırı "bulunamadı" alır ve değişmez.
- [ ] AC-8 — Tahsilat ve geri alma EventLog'dadır.
- [ ] AC-9 — Süzgeçler ve toplamları doğrudur; boş süzgeç S-2'yi gösterir.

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
