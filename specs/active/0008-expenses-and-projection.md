# Spec 0008 — Gider ve ileri projeksiyon

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0008-plan.md`
- Self-critique: done

## Intent
GM bu ay kâr mı zarar mı edildiğini ve önümüzdeki aylarda ne beklendiğini karnede görmek istiyor. Finans
giderleri kategori ve tekrar kuralıyla girer; karne gelir−gideri ve 12 aylık projeksiyonu hesaplar.
Kapsam dışı: fiş/fatura eki, KDV, bütçe.

## Requirements
- R-1: Sahip ve Finans gider ekler, düzenler, siler: tarih, kategori, tutar (0'dan büyük, kuruş kabul),
  açıklama (isteğe bağlı, en çok 500), tekrar (yok ya da aylık; isteğe bağlı son ay). Gelecek tarihli gider girilebilir.
- R-2: Aylık gider, başladığı aydan son ayına kadar (yoksa süresiz) her ay bir kez sayılır. Düzenleme bütün
  seriyi etkiler ve form bunu söyler; yalnız sonrası değişecekse seri bitirilip yenisi açılır.
- R-3: Kategoriler kuruma aittir; başlangıç listesi Personel, Kira, Pazarlama, Yazılım, Vergi ve SGK, Diğer. Sahip ve
  Finans yeni kategori ekler; ad kurum içinde Türkçe harf kuralıyla benzersizdir. Kategori silinmez.
- R-4: Karnede ay gideri, gelir−gider ve kategori dağılımı bu veriden dolar.
- R-5: Projeksiyon, gelecek aydan başlayan 12 ayın her birinde AKTİF işlerin bekleyen gelir planı satırlarını, aylık
  giderleri, tek seferlik ileri tarihli giderleri, neti ve birikimli neti gösterir (BR-15). Bitişli işlerin 12 aydan sonraki bekleyen
  toplamı ayrı satırda görünür. Geciken ve içinde bulunulan ayın bekleyen satırları projeksiyona girmez; geciken ayrı kutudadır.
- R-6: Ekleme, düzenleme, silme EventLog'a önceki/yeni değerle yazılır. Bu arada değişen gider "Gider bu arada
  değişti; sayfayı yenileyip tekrar deneyin." ile reddedilir.
- R-7: Satış ve Görüntüleyici Giderler'i görmez; karnedeki toplamları görür.

## User experience
- **Flow:** Giderler → ay seç → liste ve ay toplamı → Yeni gider → Kaydet. Karne → projeksiyon tablosu.
- **States:** S-1 ay listesi (tekrarlı işaretli) · S-2 ayda gider yok · S-3 form ve doğrulama hatası · S-4
  yeni kategori, aynı ad hatası · S-5 seriyi düzenleme uyarısı · S-6 silme onayı · S-7 karnede gider ve
  gelir−gider · S-8 karnede 12 aylık projeksiyon
- **Design reference:** Claude artifact "Şirket Karnesi — v1 kalan ekranlar", sabit sürüm `1798230006-5feb`:
  https://claude.ai/artifact/ALmoKqpHprz87UYKGmh9F4 — artboard'lar bu spec'in numarası ve S-n adıyla başlar. Mockup'taki veriler örnektir.
- **Accessibility:** görünür etiketler; hatalı alan geçersiz işaretli ve hata metni alana bağlı; durum
  yalnız renkle verilmez; pencere kapanınca odak açan düğmeye döner; dokunma hedefi en az 44 px;
  1024 px genişlikte sayfa yatay kaymaz.

## Constraints & out of scope
- Approvals: spec, plan, triage ve ship kararları Mehmet Oya'nın 2026-12-25 tarihli kalıcı talimatıyla (listedeki feature'lar
  bitene kadar sormadan önerilen seçenek uygulanır) kaydedilir; tek tek okunarak verilmiş onay değildir.
- Sensitive area: Para, Kiracı izolasyonu
- Out of scope: gider eki, bütçe, haftalık/yıllık tekrar, kategori silme ve yeniden adlandırma.

## Acceptance criteria
- [ ] AC-1 — Gider eklenir, düzenlenir, onayla silinir; 0, negatif, üç haneli kuruş, boş kategori ve 501
  karakter açıklama reddedilir (S-3, S-6).
- [ ] AC-2 — Ocak'ta başlayıp Mart'ta biten aylık gider Ocak, Şubat, Mart'ta birer kez sayılır, Nisan'da
  sayılmaz; 31 Ocak başlangıçlı gider Şubat'ta da sayılır; son ayı başlangıçtan önce olan reddedilir.
- [ ] AC-3 — " kira " varken "KİRA" eklenemez, başka kurumda eklenir (S-4).
- [ ] AC-4 — Karnede ay gideri, gelir−gider (negatif olabilir) ve kategori dağılımı doğrudur (S-7).
- [ ] AC-5 — Projeksiyon 12 satırdır, gelecek ayla başlar; gelir, gider, net ve birikimli net elle hesaplanan
  örnekle aynıdır; iptal iş, geciken satır ve tahsil edilmiş satır girmez; 12 ay sonrası toplamı doğrudur (S-8).
- [ ] AC-6 — Sahip ve Finans yazar; Satış ve Görüntüleyici'nin okuma ve yazma isteği yetkisizdir, karneyi görürler.
- [ ] AC-7 — Başka kurumun gideri ve kategorisi "bulunamadı" alır, listelerine ve karnesine girmez.
- [ ] AC-8 — Olaylar EventLog'dadır; eski sürümle değişiklik R-6 mesajını alır.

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
