# Domain

> Şirket Karnesi (Company Scorecard) — KOBİ'ler (5–100 kişi) için çok kiracılı SaaS yönetim görünümü.
> Kaynak: `sirket-karnesi-domain-brief-v2.pdf` (v2.0, Aralık 2026). Bu dosya brief'in bootstrap'ta
> onaylanan halidir; çelişkide bu dosya geçerlidir.

**Kurucu ilke:** hedef gerçekleşmesi elle girilmez, zincirden akar:
TEKLİF (sürümlü) ─kazanıldı→ İŞ ─dağıtım→ GELİR PLANI SATIRLARI ─tahsilat→ GERÇEKLEŞME ─roll-up→ HEDEF KARŞILAŞTIRMA.
Kullanıcıya çift veri girişi yaptıran her tasarım reddedilir. Ürün CRM değildir (iletişim geçmişi,
aktivite, pazarlama yok) ve muhasebe programı değildir (fatura, KDV, resmi defter yok).

**Personalar:** Sahip/GM (karne, hedefleri koyar) · Satış (teklif hattı) · Finans/Operasyon
(gelir planı, tahsilat, gider) · Görüntüleyici (salt okunur).

**v1 başarı kriterleri:** pilot şirket 4 hafta canlıda; tekliflerin ≥%80'i sistemde; aylık kapanış
≤30 dk; GM karneyi haftada ≥2 kez açıyor; "hedefin neresindeyiz" Excel'siz cevaplanıyor.

## Ubiquitous language

| Term | Meaning | Notes / not to be confused with |
|---|---|---|
| Şirket Karnesi (Scorecard) | Hesaplanan yönetim görünümü: hedef vs gerçekleşme, açık hat, gelir−gider, geciken tahsilat, ileri projeksiyon | Varlık değildir; tablo tutulmaz (BR-8) |
| Kurum / Kiracı (Organization / Tenant) | Müşteri şirket; tek para birimi, mali yıl başlangıcı, saat dilimi, gider kategorileri | Müşteri (Customer) ile karıştırma |
| Kullanıcı (User) | Kuruma bağlı kişi; rol: sahip · satış · finans · görüntüleyici; durum: etkin · davet bekliyor · kapalı | Silinmez, kapatılır (spec 0010) |
| Müşteri (Customer) | Hafif kart: unvan, iletişim, etiketler; teklif ve işlerin çapası | CRM kaydı değildir |
| Teklif (Quote) | `TKF-YYYY-NNN`; durumlu, sürümlü teklif | |
| Revizyon (QuoteRevision) | Aynı teklifin sürümü (R0, R1, …): tutar, kapsam notu, tarih | Ayrı teklif değildir; silinmez |
| Teklif Hattı (Pipeline) | Açık teklifler, durum ve yaşlarıyla | Önbelleğe alınmaz |
| Kazanma oranı (Win rate) | Kazanılan / sonuçlanan teklifler, son 12 ay | Kayıp nedenleri buradan raporlanır; kural aşağıda |
| İş (Job) | `İŞ-NNN`; kazanılan tekliften ya da doğrudan açılan sözleşme | |
| Sözleşme tutarı | İşin tutarı; teklif kaynaklıysa son revizyonun tutarı | |
| Dağıtım şablonu (Allocation template) | Tek seferlik · N eşit taksit · aylık tekrarlı (bitişli/süresiz) · elle | |
| Gelir Planı Satırı (RevenueLine) | İşin bir döneme düşen planlı tutarı; BEKLIYOR → TAHSIL_EDILDI | |
| Tahsilat (Collection) | Satırın tahsil edildi işaretlenmesi (tarih, isteğe bağlı not) | Fatura değildir |
| Geciken tahsilat (Overdue) | BEKLIYOR + dönemi geçmiş satır; hesaplanır | Ayrı durum değildir (BR-5) |
| Gider (Expense) | Tarih, kategori, tutar, açıklama, tekrar kuralı | |
| Hedef (Target) | Dönem (ay) × metrik; v1 metriği: tahsil edilen gelir | |
| Gerçekleşme (Actual) | Tahsilatların dönem toplamı | Elle girilmez |
| Dönem (Period) | `YYYY-MM` | |
| Public teklif bağlantısı | Müşterinin girişsiz, token'lı, süreli teklif görüntüleme/onay sayfası | İnternete açık tek yüzey |
| EventLog | Salt-ekleme olay kaydı: durum geçişi, revizyon, hedef değişikliği, güvenlik olayları | |

## Business rules

- **BR-1:** Revizyon salt-eklemedir; eski sürüm silinmez, değişmez. Geçerli sürüm son sürümdür.
- **BR-2:** Teklif durumları: TASLAK → GÖNDERİLDİ ⇄ REVİZYONDA → KAZANILDI | KAYBEDİLDİ | VAZGEÇİLDİ. Bu üç sonuç durumu kapalıdır; kapalı tekliften geçiş yoktur.
- **BR-3:** KAYBEDİLDİ'ye neden kodu (fiyat / rakip / zamanlama / diğer) olmadan geçilemez.
- **BR-4:** KAZANILDI bir iş açar; sözleşme tutarı son revizyonun tutarıdır. Teklifsiz (doğrudan) iş de açılabilir. İş durumları: AKTİF → TAMAMLANDI | İPTAL.
- **BR-5:** GECİKTİ ayrı durum değildir: BEKLIYOR ve dönemi kurum saat diliminde geçmiş satır GECİKTİ sayılır.
- **BR-6:** Gerçekleşme = tahsilat (nakit esası). Elle gerçekleşme girişi yoktur.
- **BR-7:** Her hedef değişikliği tarihçeye yazılır (kim, ne zaman, eski değer). Çeyrek ve yıl hedefi ay hedeflerinin toplamıdır; elle girilen çeyrek hedefi toplamdan farklıysa uyarı gösterilir.
- **BR-8:** Karne hesaplanır; ayrı toplam tablosu tutulmaz.
- **BR-9:** Tutarlar KDV hariçtir ve tek para birimindedir (kurum ayarı).
- **BR-10:** EventLog ve public onay kaydı salt-eklemedir; değiştirilemez.
- **BR-11:** Teklif kimliği `TKF-YYYY-NNN`, iş kimliği `İŞ-NNN`; numara her kiracıda ayrı sırayla gider.
- **BR-12:** Bir işin gelir planı satırlarının toplamı sözleşme tutarına eşittir (süresiz aylık tekrarlı işler hariç).
- **BR-13:** Kısmi tahsilatta satır bölünür: tahsil edilen kısım TAHSIL_EDILDI, kalan kısım yeni ve bağlı bir BEKLIYOR satırı olur; BR-12 korunur.
- **BR-14:** Ay kapanışı kilitlemez: geçmiş ay düzeltilebilir, her düzeltme EventLog'a yazılır.
- **BR-15:** Projeksiyon ufku: bitişli işlerde sözleşme sonu, süresiz aylık işlerde 12 ay ileri. Tekrarlı giderler aynı ufukla projekte edilir.
- **BR-16:** Public onay sayfası "sipariş teyididir, e-imza değildir" metnini gösterir; onay, tutar ve revizyon özetini yeniden gösterdikten sonra alınır ve işin açılışını tetikler.

### Teklif kuralları (spec 0003)

- **Numara:** `TKF-YYYY-NNN`; yıl, teklifin açıldığı anın kurum saat dilimindeki yılıdır; sıra her
  kiracı ve yıl için ayrıdır, yıl dönünce 001'den başlar. Numara teklif açılırken (TASLAK) verilir ve
  değişmez.
- **R0 ve taslak:** Taslak müşteriye gitmediği için R0 yerinde düzenlenir; gönderilen sürüm bir daha
  değişmez. Gönderilmiş teklife revizyon eklenince teklif REVİZYONDA olur; aynı anda yalnız bir açık
  (gönderilmemiş) revizyon olur, o gönderilene kadar düzenlenebilir.
- **Geçerli tutar:** son revizyonun tutarıdır; Teklif Hattı ve kazanılan tutar bunu kullanır.
- **Yaş:** ilk gönderimden bu yana (taslakta açılıştan bu yana) geçen gün, kurum saat diliminde
  takvim günü olarak sayılır; kapalı teklifin yaşı yoktur ("—").
- **Süresi geçti:** geçerli revizyonun geçerlilik tarihi kurum saat dilimindeki bugünden önceyse açık
  teklif "Süresi geçti" diye işaretlenir; durum değişmez. Süresi geçmiş taslak gönderilemez.
- **Kapanış:** taslak yalnız VAZGEÇİLDİ ile kapanır; KAZANILDI ve KAYBEDİLDİ yalnız gönderilmiş
  (GÖNDERİLDİ / REVİZYONDA) teklife olur. KAZANILDI'da kazanılan tutar son revizyonun tutarıdır;
  KAYBEDİLDİ neden kodu ister (BR-3). Kapalı teklif değişmez, devredilmez.
- **Görünürlük ve devir:** Satış yalnız sorumlusu olduğu teklifleri görür; Sahip ve Finans hepsini
  (Finans yalnız okur). Sorumluyu yalnız Sahip değiştirir, hedef aynı kurumda Sahip ya da Satış olur.
- **Müşteri unvanı:** kurum içinde benzersizdir; karşılaştırma baştaki/sondaki boşluk atılmış,
  Türkçe kurala göre küçük harfe çevrilmiş anahtarla yapılır (`İ`→`i`, `I`→`ı`).
- **Kazanma oranı (spec 0004):** kazanılan / sonuçlanan teklif; kapanış günü kurum saat diliminde
  bugünden 12 ay öncesinden sonra olan teklifler sayılır (tam 12 ay önce bugün kapanan sayılmaz).
  Sonuçlanan = KAZANILDI + KAYBEDİLDİ + gönderildikten sonra VAZGEÇİLDİ; hiç gönderilmeden vazgeçilen
  taslak müşteri kararı içermez, sayılmaz. Yüzde tam sayıya, yarım yukarı yuvarlanır; sonuçlanan
  yoksa oran yoktur ("—"). Satış yalnız kendi tekliflerinin oranını görür.
- **Karnede açık hat (spec 0004):** açık tekliflerin geçerli tutarlarının toplamı ve sayısıdır;
  kurumun tamamı için hesaplanır ve dört rol de aynı toplamı görür.
- Her teklif geçişi (açılış, gönderim, revizyon, kapanış, devir) EventLog'a önce/sonra ve kimin
  yaptığıyla yazılır (BR-10).

### Kullanıcı kuralları (spec 0010)

- **Tek kurum:** bir e-posta bütün sistemde tek kullanıcıdır (büyük/küçük harf farkı aynı e-postadır).
  Kullanılan e-posta davet edilince hangi kurumda olduğu söylenmez: "Bu e-posta kullanılamıyor."
- **Durum:** davet edilen kullanıcı parolasını belirleyene kadar DAVET BEKLİYOR'dur ve giremez; sonra
  ETKİN olur. KAPALI kullanıcı giremez, kayıtları ve teklifleri kalır, Sahip yeniden açabilir.
- **Son Sahip:** kurumda her an en az bir etkin Sahip kalır; son etkin Sahip'in rolü değişmez, hesabı
  kapanmaz. Davet bekleyen Sahip sayılmaz.
- **Bağlantı:** davet 7 gün, parola sıfırlama 24 saat geçerlidir; tek kullanımlıktır ve yenisi eskisini
  geçersiz kılar. Bağlantıyı Sahip iletir; sistem e-posta göndermez. Bağlantıyı oluşturan kişi etkin
  Sahip olmaktan çıkınca (rolü değişir ya da hesabı kapanır) ya da parolasını bağlantıyla yeniden
  belirleyince oluşturduğu açık bağlantıların hepsi biter, gerçek davetleri de. Davet bekleyen
  kullanıcı listede kalır; bir Sahip (parolasını yenileyen kişi de) onu yeniden davet eder.
- **Teklif sorumlusu** olarak yalnız etkin kullanıcı seçilir.
- Davet, rol, kapatma, açma, bağlantı ve parola belirleme EventLog'a önce/sonra ve kimin yaptığıyla yazılır.

## Key domain invariants

- Bir kiracının verisi başka bir kiracıya hiçbir yoldan (sorgu, önbellek, public uç, içe aktarım) görünmez.
- Revizyon, EventLog ve onay kayıtları silinmez ve değişmez.
- Bir işin planı sözleşme tutarından sessizce sapmaz (BR-12, BR-13).
- Gerçekleşme yalnız tahsilattan doğar.

## Sensitive areas

1. **Kiracı izolasyonu** — `tenant_id` filtresi, tenant çözümleme, önbellek anahtarları, içe aktarımın hedef kiracısı.
2. **Kimlik ve yetki** — giriş, JWT ve yenileme, parola, hesap kilidi, RBAC pipeline'ı.
3. **Public teklif onayı** — token üretimi ve doğrulaması, süre, onay kaydı, public uç rate limit'i.
4. **Para** — tutarlarla çalışan her kural: dağıtım ve yuvarlama, tahsilat ve kısmi tahsilat (BR-12, BR-13), karne toplamları, hedef roll-up, projeksiyon.
