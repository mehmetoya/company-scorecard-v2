# Spec 0012 — Excel'den içe aktarım ve müşteri etiketleri

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0012-plan.md`
- Self-critique: done

## Intent
Pilot şirket Excel'deki müşterilerini, açık tekliflerini ve giderlerini elle yeniden yazmadan ürüne taşır; müşterilerini etiketle
gruplar. Başarı: bir kişi üç dosyayı yardım almadan yükler, hatasını satır ve sütunundan bulur, aynı dosyayı yeniden
yüklemek zarar vermez.

## Requirements
- R-1: Müşteri, açık teklif ve gider için ayrı şablon (.xlsx) indirilir. Şablonda başlık satırı, metinle açıklanan ikinci sayfa vardır.
- R-2: Akış: şablon → yükleme → önizleme → onay → kayıt. Önizleme hiçbir şey yazmaz; onay dosyayı baştan doğrular.
- R-3: Hatalar Excel satır numarası, sütun harfi ve adı, hücredeki değer ve sorunla listelenir. Bir hata bile varsa hiçbir kayıt oluşmaz.
- R-4: Aynı dosya ya da ona satır eklenmiş hâli yeniden yüklenince daha önce aktarılan satırlar atlanır, yalnız yenileri kaydedilir.
  Müşteride ölçü unvandır: kayıtlı müşteri atlanır, kartı değişmez. Aynı dosyada birbirinin aynısı iki gider iki kayıttır.
- R-5: Yalnız `.xlsx`, en çok 5 MB ve 5.000 veri satırı kabul edilir; açılınca aşırı büyüyen dosya reddedilir. Formül hücresi
  hesaplanmaz: metin sütununda metin olarak saklanır, tarih ve tutarda hatadır.
- R-6: Tarih `31.12.2026`, `31/12/2026`, `2026-12-31` ya da Excel tarihi; tutar `1.234,56`, `1234,56`, `₺1.234,56`, `1.234,56 TL` ya da
  Excel sayısı olabilir. İki türlü okunabilen değer (`1.5`, `1,234.56`, `31.12.26`) tahmin edilmez, hatadır.
- R-7: Müşteri ve teklifi Sahip ve Satış, gideri Sahip ve Finans aktarır. Kayıtlar her zaman yükleyenin kurumuna yazılır; dosyadaki
  ad ve e-postalar yalnız o kurumda aranır.
- R-8: Teklif satırı: müşteri (kayıtlı unvan), başlık, tutar, geçerlilik; isteğe bağlı gönderim tarihi (boşsa TASLAK, doluysa o gün
  GÖNDERİLDİ), sorumlunun e-postası (boşsa yükleyen; Satış yalnız kendisi) ve kapsam notu. Gönderilmiş teklifin geçerliliği
  geçmiş olabilir ("Süresi geçti").
- R-9: Gider satırı: tarih, kategori (kayıtlı ad), tutar; isteğe bağlı açıklama, tekrar (Yok, Aylık) ve son ay (`06.2027`).
- R-10: Müşteri kartında en çok 10 etiket bulunur (her biri en çok 30 karakter); Türkçe büyük/küçük harf farkı aynı etikettir.
  Etiketler listede görünür, liste etikete göre süzülür, şablonda virgülle yazılır.
- R-11: Aktarılan her teklif ve gider mevcut olayını, her aktarım ayrıca kimin ne zaman kaç kayıt eklediğini EventLog'a yazar.

## User experience
- **Flow:** Müşteriler / Teklif Hattı / Giderler → Excel'den aktar → şablonu indir → dosyayı seç → Önizle → Kaydet → listeye dön.
- **States:** S-1 şablon ve yükleme · S-2 dosya kabul edilmedi · S-3 hatalı satırlar · S-4 önizleme ve onay · S-5 kaydedildi ·
  S-6 aynı dosya ikinci kez · S-7 müşteri etiketleri ve süzgeç
- **Design reference:** Claude artifact "Şirket Karnesi — Excel içe aktarım (spec 0012)", sabit sürüm `1798246791-c6f2`:
  https://claude.ai/artifact/CR7LXADymVWQVeFXrbHt9x — artboard'lar S-n adıyla başlar. Mockup'taki veriler örnektir.
- **Accessibility:** dosya alanının görünür etiketi var, hata metni alana bağlı; sonuç başlığı duyurulur ve odak ona gider; durum
  yalnız renkle verilmez; dokunma hedefi en az 44 px; 1024 px genişlikte sayfa yatay kaymaz.

## Constraints & out of scope
- Approvals: spec, plan, triage ve ship kararları Mehmet Oya'nın 2026-12-26 tarihli kalıcı talimatıyla (beş iş bitene kadar onay
  beklemeden önerilen seçenek uygulanır) kaydedilir; tek tek okunarak verilmiş onay değildir.
- Sensitive area: Kiracı izolasyonu (içe aktarımın hedef kiracısı), Para
- Karar: bilinmeyen müşteri ve kategori otomatik açılmaz, hatadır; yazım hatası silinemeyen bir kayıt doğurmasın.
- Out of scope: iş, tahsilat ve hedef aktarımı; kapalı teklif geçmişi; dışa aktarım; aktarımı geri alma; `.xls` ve `.csv`; var olan
  kaydı dosyadan güncelleme.

## Acceptance criteria
- [ ] AC-1 — Üç şablon iner; indirilen şablon doldurulup yüklenince önizleme kayıt sayısını ve satırları gösterir, veritabanı değişmez;
  onaydan sonra kayıtlar listelerde ve karnede doğru tutarla görünür (S-1, S-4, S-5).
- [ ] AC-2 — Hatalı dosyada her sorun doğru satır, sütun ve değerle listelenir; önizleme de onay da hiçbir kayıt bırakmaz (S-3).
- [ ] AC-3 — Aynı dosya ikinci kez, yeniden kaydedilmiş hâliyle ve iki istekte aynı anda onaylanınca mükerrer kayıt oluşmaz; satır
  eklenmiş hâlinde yalnız yeni satır kaydedilir (S-6).
- [ ] AC-4 — R-6'daki her biçim doğru değere çevrilir, belirsiz ve geçersiz olanlar hatadır; formül hücresi R-5'teki gibi davranır.
- [ ] AC-5 — 5.000 satır kabul, 5.001 ret; 5 MB'tan büyük, `.xlsx` olmayan, bozuk ve açılınca aşırı büyüyen dosya anlaşılır mesajla
  reddedilir, sunucu hatası olmaz (S-2).
- [ ] AC-6 — Yetkisiz rol şablon, önizleme ve onayda reddedilir, ekranı görmez; Satış başkası adına teklif aktaramaz.
- [ ] AC-7 — Başka kurumun müşterisi, kategorisi ve kullanıcısı dosyada "yok" sayılır; aynı dosyayı iki kurum da aktarabilir ve
  birbirinin kaydını görmez.
- [ ] AC-8 — Gönderim tarihli satır GÖNDERİLDİ olur, yaşı o günden sayılır; numaralar sırayla ve mükerrersizdir; aynı anda elle açılan
  teklif de ayrı numara alır; R-11 olayları EventLog'dadır.
- [ ] AC-9 — Etiketler kartta eklenir, değişir ve kaldırılır; sınır ve aynı etiket kuralı uygulanır; liste etikete göre süzülür (S-7).

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 2 |
| Review findings: real / noise / deferred | 9 / 4 / 3 (REVIEW ve VERIFY birlikte) |
| Regressions introduced | 0 (bilinen) |
| Bugs escaped to production | production yok |
