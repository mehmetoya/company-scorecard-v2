# Spec 0003 — Müşteri ve teklif: TKF numarası, revizyon zinciri, durum akışı, Teklif Hattı

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0003-plan.md`
- Self-critique: done

## Intent
Satış sorumlusu tekliflerini bugün e-postada ve Excel'de tutuyor; GM "hattımızda ne var, ne kadar
eski" sorusunu ancak birine sorarak öğreniyor. Bu spec ile teklif sistemde açılır, müşteriye
gittikten sonraki her değişiklik silinmeyen bir revizyon olur ve teklif kazanıldı, kaybedildi
(nedeniyle) ya da vazgeçildi diye kapanır; Teklif Hattı açık teklifleri durum ve yaşıyla tek
ekranda gösterir. Başarı: pilot şirket açık tekliflerini sisteme girebilir ve hattın durumu
Excel'siz okunur; ilk gerçek kiracı verisi yazılırken kiracı izolasyonu testi gerçekten koruma
sağlar (backlog B-12). Kapsam dışı: kazanılan tekliften iş açma ve gelir planı (İş spec'i),
kazanma oranı ve karnedeki açık hat sayısı (spec 0004), Excel'den içe aktarım, public onay
bağlantısı, teklif PDF'i.

## Requirements
- R-1: Sahip ve Satış rolündeki kullanıcı müşteri, başlık, tutar, geçerlilik tarihi ve isteğe
  bağlı kapsam notuyla teklif açar. Teklif TASLAK durumunda ve R0 sürümüyle açılır, açıldığı anda
  numarasını alır: `TKF-YYYY-NNN`. YYYY açılış anının kurum saat dilimindeki yılıdır; NNN her
  kurumda her yıl 001'den başlar, 999'dan sonra dört haneye geçer. Verilmiş bir numara başka bir
  teklife verilmez; VAZGEÇİLDİ teklif numarasını korur (BR-11).
- R-2: Tutar Türk lirası, KDV hariç ve kuruşsuz tam sayıdır; 0'dan büyük olmalıdır. Başlık zorunludur
  (en çok 200 karakter); kapsam notu isteğe bağlıdır (en çok 2000 karakter); geçerlilik tarihi
  zorunludur ve kurum saat dilimindeki bugünden önce olamaz. Geçersiz bir alan teklifi kaydettirmez; kullanıcı hangi alanın neden reddedildiğini
  alanın yanında görür ve girdiği değerler korunur (S-3).
- R-3: TASLAK teklifin R0'ı müşteriye gitmediği için serbestçe düzenlenir; düzenleme yeni sürüm
  açmaz. "Gönder" teklifi GÖNDERİLDİ yapar. Gönderilmiş bir teklifte tutar, kapsam notu ya da
  geçerlilik değişikliği yalnız yeni revizyonla yapılır: R1, R2… sırayla açılır, teklif REVİZYONDA
  olur; revizyon gönderilince teklif yeniden GÖNDERİLDİ olur. Eski sürümler silinmez ve
  değişmez; teklifin geçerli tutarı son revizyonun tutarıdır (BR-1). REVİZYONDA iken açık
  revizyon gönderilmeden ikinci bir revizyon açılmaz; açık revizyon gönderilene kadar
  düzenlenebilir. Gönderilecek sürümün geçerlilik tarihi geçmişse gönderim reddedilir; kullanıcı
  önce tarihi düzenler (TASLAK ya da açık revizyon) veya yeni revizyon açar.
- R-11: Bir teklif, kullanıcı ekranı açtıktan sonra başka biri tarafından değiştirildiyse
  (düzenleme, gönderim, revizyon, sonuçlandırma, devir) kullanıcının değişikliği "Teklif bu arada
  değişti; sayfayı yenileyip tekrar deneyin." mesajıyla reddedilir ve hiçbir şey yazılmaz.
- R-4: Teklif sonuçlandırılır: KAZANILDI ya da KAYBEDİLDİ yalnız GÖNDERİLDİ veya REVİZYONDA
  tekliften; VAZGEÇİLDİ her açık durumdan (TASLAK dahil). KAYBEDİLDİ bir neden kodu ister:
  fiyat, rakip, zamanlama, diğer (BR-3). KAZANILDI teklif son revizyonun tutarını kazanılan tutar
  olarak kaydeder; bu spec'te iş açılmaz (İş spec'i kazanılmış teklifleri iş açmak için kullanır).
  Sonuçlanmış teklif kapanır: revizyon eklenmez, alanları ve durumu değişmez (BR-2).
- R-5: Teklif Hattı ekranı (S-1) kurumun tekliflerini listeler: başlık, numara ve geçerli
  revizyon, müşteri, sorumlu (Sahip ve Finans için), geçerli tutar, durum ve yaş. Başlıkta açık
  tekliflerin (TASLAK, GÖNDERİLDİ, REVİZYONDA) sayısı ve geçerli tutarlarının toplamı görünür.
  Yaş, ilk gönderimden bu yana geçen tam gün sayısıdır (TASLAK için açılıştan bu yana; kurum saat
  diliminde); kapanmış teklifte yaş gösterilmez. Geçerlilik tarihi geçmiş açık teklif "Süresi
  geçti" işaretini taşır, durumu değişmez. Liste durum (Tümü, Açık, Kapanmış) ve sorumluya göre
  süzülür ve numara, başlık ya da müşteri unvanıyla aranır; arama parça eşleşir ve Türkçe
  kurallarıyla büyük/küçük harf ayırmaz (i/İ, ı/I). Seçilen teklifin revizyon zinciri
  (sürüm, tutar, not, tarih, gönderildi mi) yanında görünür. Bu ekran önbelleğe alınmaz: bir
  değişiklik ekranın bir sonraki yüklenişinde görünür.
- R-6: Müşteri hafif bir karttır: unvan zorunlu (en çok 200 karakter), iletişim kişisi, e-posta ve
  telefon isteğe bağlı. Unvan kurum içinde benzersizdir; büyük/küçük harf ve baştaki/sondaki
  boşluk farkı (Türkçe kurallarıyla) aynı unvan sayılır. Başka bir kurumda aynı unvan serbesttir. Sahip ve Satış müşteri
  ekler ve düzenler; teklif formundan da müşteri eklenebilir (S-6, S-3). Müşteri silinmez.
- R-7: Yetki (`docs/security.md` RBAC matrisi): Sahip bütün teklifleri görür, değiştirir ve teklifin
  sorumlusunu yalnız kendi kurumundaki bir Sahip ya da Satış kullanıcısına devreder; başka rolden
  ya da başka kurumdan bir kullanıcıya devir reddedilir. Satış yalnız sorumlusu olduğu teklifleri
  görür ve değiştirir; açtığı teklifin sorumlusu kendisidir. Satış kurumun bütün müşterilerini
  görür (teklif açabilmek için); kısıt yalnız tekliflerdedir. Finans bütün teklifleri ve
  müşterileri okur, hiçbirini değiştiremez (S-7). Görüntüleyici teklif ve müşteri ekranlarını
  görmez. Görme yetkisi olmayan bir teklif "bulunamadı" ile yanıtlanır, var olduğu açığa vurulmaz.
- R-8: Kiracı izolasyonu: bir kurumun müşterisi ve teklifi başka bir kuruma hiçbir yoldan
  görünmez ve değiştirilemez; başka kurumun kaydına yapılan her istek "bulunamadı" ile yanıtlanır.
  İzolasyon testi, kurum süzgeci kaldırıldığında gerçekten başarısız olur (backlog B-12).
- R-9: Durum geçişleri, revizyonlar ve sorumlu devri olay kaydına (EventLog) salt-ekleme olarak
  yazılır: kurum, teklif, olay, önceki ve yeni değer, kim, ne zaman (BR-10). Olay kaydı
  değiştirilemez ve silinmez; bu spec'te ekranda gösterilmez.
- R-10: Teklif Hattı yüklenemezse kullanıcı bir hata mesajı, destek için bir kod ve "Tekrar dene"
  düğmesi görür (S-8; 0001 S-6 ile aynı davranış).

## User experience
- **Flow:** Menüden Teklif Hattı → liste (S-1) ya da hiç teklif yoksa boş durum (S-2) → "Yeni
  teklif" → form (S-3); müşteri listede yoksa "Yeni müşteri ekle" → müşteri formu (S-6) → forma
  dönüş → "Taslak olarak kaydet" → listede TASLAK. Teklif seçilir → revizyon zinciri → "Gönder".
  Gönderilmiş teklifte "Revizyon ekle" (S-4) → kaydet (REVİZYONDA) → gönder (GÖNDERİLDİ).
  "Sonuçlandır" (S-5) → Kazanıldı / Kaybedildi (neden) / Vazgeçildi → liste. Menüden Müşteriler →
  liste ve yeni müşteri (S-6).
- **States:**
  - S-1 Teklif Hattı — liste ve seçili teklifin revizyon zinciri (Sahip; Sorumlu sütunu var)
  - S-2 Teklif Hattı — henüz teklif yok (açıklama ve "Yeni teklif")
  - S-3 Yeni teklif — doğrulama hatası (alan yanında mesaj, değerler korunur)
  - S-4 Revizyon ekle — gönderilmiş teklif (yeni sürüm numarası ve önceki sürümler)
  - S-5 Sonuçlandır — kayıp nedeni zorunlu (kapanışın geri alınamayacağı söylenir)
  - S-6 Müşteriler — liste, yeni müşteri, aynı unvan hatası
  - S-7 Teklif Hattı — salt okunur (Finans; Yeni teklif, Revizyon ekle, Sonuçlandır yok)
  - S-8 Teklif Hattı — yüklenemedi (mesaj, destek kodu, Tekrar dene)
- **Design reference:** Claude artifact "Şirket Karnesi — Spec 0003 mockup: müşteri ve teklif",
  sabit sürüm `1797771193-90de` (2026-12-20):
  https://claude.ai/artifact/33idrYJYngeFTLd9UN95NP — artboard'lar S-1…S-8 adlarını taşır.
  Bilgi mimarisi brief v2.0 §5 Ekran 2'den, görsel dil spec 0001 ve 0002 mockup'larından
  alınmıştır. Mockup'taki örnek müşteri, tutar ve tarihler örnektir. Tasarımın sonraki bir sürümü
  bu spec'i değiştirmez; değişiklik R-08 ile spec değişikliğidir.
- **Accessibility:** Liste gerçek bir tablodur (başlık hücreleri ve başlık metni); durum yalnız
  renkle değil yazıyla da okunur. Form alanlarının görünür etiketi vardır; hatalı alan geçersiz
  olarak işaretlenir ve hata metni alana bağlıdır; form üstündeki özet hata ekran okuyucuya
  duyurulur (alert). Sonuçlandır penceresi açılınca odak pencereye gelir, Esc ve Vazgeç
  pencereyi kapatıp odağı Sonuçlandır düğmesine döndürür. Metin kontrastı en az 4.5:1, dokunma
  hedefleri en az 44 px. Masaüstü ekrandır (brief §7: v1'de yalnız karne telefonda okunur); dar
  pencerede tablo kendi kutusunda yatay kayar, sayfa kaymaz.

## Constraints & out of scope
- Sensitive area: Kiracı izolasyonu
- Tutarlar KDV hariç ve kurumun tek para birimindedir (BR-9); v1 kurumları TL kullanır.
- Dev seed'e örnek müşteri ve teklif eklenip eklenmeyeceği plan kararıdır; Boreas ve Kuzey
  kurumlarının kayıtları izolasyon testlerinde kullanılır.
- Performans hedefi (brief §7): kurum başına yılda en çok 2.000 teklif; Teklif Hattı bu hacimde 2
  saniyenin altında açılır.
- Out of scope: kazanılan tekliften iş açma, dağıtım şablonu ve gelir planı (İş spec'i); kazanma
  oranı ve karnedeki "açık teklif hattı" sayısı (spec 0004); Excel'den müşteri ve teklif içe
  aktarımı; public teklif onay bağlantısı (BR-16); teklif PDF'i; müşteri etiketleri ve müşteri
  silme; kapanmış bir teklifi yeniden açma; olay kaydının ekranda gösterilmesi; teklif hattında
  sayfalama (2.000 teklif/yıl hacmi tek listede kalır).
- Split: proposed 0003 (müşteri + teklif yaşam döngüsü + Teklif Hattı + B-12) and 0004 (kazanma
  oranı + karnede açık hat) — Mehmet Oya, 2026-12-20, clarify kararı.

## Acceptance criteria
- [ ] AC-1 — Satış geçerli bilgilerle teklif açınca teklif TASLAK, R0 ve sorumlusu kendisi olarak
  açılır ve kurumun o yılki ilk teklifiyse `TKF-2026-001`, sonrakiyse `TKF-2026-002` numarasını
  alır. Başka kurumun teklifleri bu sırayı etkilemez. Kurum saat diliminde 31 Aralık 23:59'da
  açılan teklif o yılın, 1 Ocak 00:00'da açılan yeni yılın 001 numarasını alır. Aynı anda açılan
  iki teklif farklı numara alır.
- [ ] AC-2 — Tutar 0, negatif, kuruşlu ya da boşsa, başlık boş ya da 201 karakterse, kapsam notu
  2001 karakterse, geçerlilik tarihi ya da müşteri yoksa, geçerlilik tarihi dünse teklif
  kaydedilmez; S-3'teki gibi alanın yanında neden görünür ve girilen değerler korunur. Tutar 1,
  başlık 200, not 2000 karakter ve geçerlilik tarihi bugün ile kaydedilir.
- [ ] AC-3 — TASLAK teklifin tutarı düzenlenince sürüm R0 kalır. Gönder'den sonra teklif
  GÖNDERİLDİ olur; ardından tutar değişikliği yalnız Revizyon ekle ile yapılır: R1 açılır, teklif
  REVİZYONDA olur, R0'ın tutarı ve notu değişmeden zincirde görünür; R1 gönderilince teklif
  GÖNDERİLDİ olur ve geçerli tutarı R1'in tutarıdır. REVİZYONDA iken ikinci bir revizyon açılamaz.
  Geçerlilik tarihi geçmiş bir TASLAK gönderilemez; tarih düzenlenince gönderilir. İki sekmeden
  aynı anda revizyon açılırsa biri kabul edilir, diğeri R-11 mesajıyla reddedilir ve zincirde tek
  yeni sürüm vardır.
- [ ] AC-4 — Gönderilmiş teklif Kazanıldı ile kapanır ve kazanılan tutar son revizyonun tutarıdır;
  Kaybedildi neden seçilmeden kabul edilmez, nedenle kapanır; TASLAK teklif Vazgeçildi ile kapanır
  ama Kazanıldı ya da Kaybedildi yapılamaz. Kapanmış bir teklife revizyon eklenemez, alanı ve
  durumu değiştirilemez. Aynı teklif iki sekmeden aynı anda sonuçlandırılırsa yalnız biri kabul
  edilir, diğeri R-11 mesajıyla reddedilir.
- [ ] AC-5 — Teklif Hattı başlığında açık tekliflerin sayısı ve geçerli tutar toplamı doğrudur
  (kapanmışlar sayılmaz); her satırda S-1'deki sütunlar vardır; ilk gönderimi 21 gün önce olan
  teklifin yaşı "21 g", TASLAK'ın yaşı açılıştan bu yana gün, kapanmışınki boştur; geçerlilik
  tarihi dün olan açık teklif "Süresi geçti" taşır ve durumu değişmez. Durum ve sorumlu süzgeci ve
  arama listeyi daraltır ("vega" ve "VEGA" "Vega Lojistik"i, "ışık" "IŞIK Yapı"yı bulur); seçilen teklifin revizyon zinciri görünür. Hiç teklif yoksa S-2
  görünür; liste alınamazsa S-8 (mesaj, destek kodu, Tekrar dene) görünür.
- [ ] AC-6 — Müşteri unvanı zorunludur; kurumda "Vega Lojistik" varken " vega lojistik " eklenemez
  ve S-6'daki hata görünür; başka kurumda aynı unvan eklenebilir. Müşteri düzenlenebilir; teklif
  formundan eklenen müşteri formda hemen seçilebilir.
- [ ] AC-7 — Satış yalnız sorumlusu olduğu teklifleri listede görür; başka bir Satış kullanıcısının
  teklifini açma, değiştirme ya da sonuçlandırma isteği "bulunamadı" ile yanıtlanır; Satış teklif
  formunda kurumun bütün müşterilerini seçebilir. Sahip bütün teklifleri görür ve bir teklifi
  başka bir Satış kullanıcısına devreder; devirden sonra yeni sorumlu teklifi görür, eskisi
  görmez. Finans ya da Görüntüleyici kullanıcısına ya da başka kurumdan bir kullanıcıya devir
  reddedilir. Finans bütün teklifleri ve müşterileri görür; ekranda
  değiştirme düğmesi yoktur (S-7) ve değiştirme isteği yetkisiz olarak reddedilir. Görüntüleyici
  menüde Teklif Hattı ve Müşteriler'i görmez; doğrudan istek yetkisiz olarak reddedilir.
- [ ] AC-8 — Başka bir kurumun teklifine ya da müşterisine (kimliğiyle) yapılan okuma, değiştirme,
  gönderme, revizyon ve sonuçlandırma istekleri "bulunamadı" ile yanıtlanır; listelerde ve
  aramada yalnız kendi kurumunun kayıtları görünür. Kurum süzgeci kaldırıldığında bu izolasyon
  testleri başarısız olur (B-12).
- [ ] AC-9 — Gönderme, revizyon, sonuçlandırma ve sorumlu devri olay kaydına kurum, teklif, olay,
  önceki ve yeni değer, kim ve ne zaman ile yazılır; bir olay kaydı sonradan değiştirilemez ve
  silinemez.
- [ ] AC-10 — Liste tablo başlıklarıyla okunur ve durum yazıyla verilir; hatalı alan geçersiz
  işaretlidir ve hata metni ona bağlıdır, form üstü hata özeti duyurulur; Sonuçlandır penceresi
  açılınca odak içine gelir, Esc ile kapanınca odak Sonuçlandır düğmesine döner; dokunma
  hedefleri en az 44 px; 1024 px genişlikte sayfa yatay kaymaz.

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
