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
| Public teklif bağlantısı | Müşterinin girişsiz, anahtarlı, süreli teklif görüntüleme/onay sayfası | İnternete açık tek yüzey; kurallar aşağıda (spec 0009) |
| Müşteri onayı (QuoteApproval) | Müşterinin verdiği sipariş teyidinin değişmez kaydı: ad, zaman, IP, revizyon, tutar | E-imza değildir (BR-16) |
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
- **BR-15:** Projeksiyon ufku: bitişli işlerde sözleşme sonu, süresiz aylık işlerde 12 ay ileri. Tekrarlı giderler aynı ufukla projekte edilir. Karne gelecek aydan başlayan 12 ayı ay ay gösterir; bitişli işin 12 aydan sonraki bekleyen tutarı ayrı satırdır (spec 0008).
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

### İş kuralları (spec 0005)

- **Numara:** `İŞ-NNN`; sıra kiracıda 001'den başlar, yıla göre sıfırlanmaz, numara bir daha verilmez.
- **Açılış:** teklif KAZANILDI ile kapanınca iş ve planı aynı kayıtta açılır; müşteri ve başlık teklifin,
  sözleşme tutarı son revizyonundur. İş açılamazsa teklif açık kalır. Dağıtım seçilmezse plan tek
  seferlik ve içinde bulunulan aydır. Bir teklifin en çok bir işi olur; Sahip, işi olmayan kazanılmış
  tekliften ya da teklifsiz iş açar.
- **Dağıtım:** tek seferlik · eşit taksit (2–60, ardışık aylar) · aylık bitişli (en çok 60 ay) · aylık süresiz.
  Bölünen tutar kuruşa aşağı yuvarlanır, kalan son satıra eklenir. Süresiz işte sözleşme tutarı her ayın
  tutarıdır. Aylar 2000–2099 arasındadır; bölününce 0,00 kalan satır reddedilir.
- **Süresiz plan:** içinde bulunulan aydan 12 ay ilerisine kadar uzar; ufka giren ay bir kez eklenir, elle
  çıkarılan ay geri gelmez. Sahip bir kez son ay seçerek bitirir: sonraki bekleyen satırlar çıkar, tahsil
  edilenler kalır, son ay ufkun ötesindeyse (en çok 60 ay) aradaki aylar eklenir.
- **Plan düzenleme:** yalnız AKTİF işin BEKLİYOR satırları değişir; tahsil edilen + bekleyen toplamı sözleşme
  tutarına kuruşu kuruşuna eşit değilse kaydedilmez (süresiz iş hariç).
- **Kapanış:** TAMAMLANDI yalnız bekleyen satır kalmayınca (süresiz iş önce bitirilince) seçilir. İPTAL edilen
  işin bekleyen satırları görünür, hiçbir toplama girmez. Kapalı iş değişmez, yeniden açılmaz.
- **Görünürlük:** Satış ve Finans bütün işleri okur, yalnız Sahip yazar; Görüntüleyici görmez.
- Açılış, plan düzenleme, bitirme, tamamlama ve iptal EventLog'a önce/sonra ve kimin yaptığıyla yazılır
  (BR-10). Süresiz planın kendiliğinden uzaması olay yazmaz.

### Gider ve projeksiyon kuralları (spec 0008)

- **Gider:** tarih, kategori, tutar (0'dan büyük, kuruş kabul), isteğe bağlı açıklama, tekrar (yok ya da aylık).
  Gelecek tarihli ve geçmiş aya ait gider girilebilir. Ay gideri bütün ayı sayar, ayın ileri günleri dahil.
- **Aylık gider** tek kayıttır; başladığı aydan son ayına kadar (yoksa süresiz) her ay bir kez sayılır. Aylar
  hesaplanır, satır olarak yazılmaz. 31'inde başlayan gider kısa ayda ayın son gününde sayılır.
- **Seri:** düzenleme ve silme serinin bütün aylarını etkiler, geçmiş aylar dahil. Yalnız sonrası değişecekse
  seriye son ay verilir ve yeni gider açılır.
- **Kategori** kuruma aittir; Personel, Kira, Pazarlama, Yazılım, Vergi ve SGK, Diğer ile başlar. Ad, müşteri unvanı
  gibi Türkçe kurala göre küçük harfe çevrilmiş anahtarla benzersizdir. Kategori silinmez, adı değişmez.
- **Projeksiyon:** gelecek aydan başlayan 12 ayın her birinde AKTİF işlerin bekleyen satırları, aylık ve tek seferlik
  giderler, net ve birikimli net. Geciken satırlar ve içinde bulunulan ayın satırları hiçbir aya girmez; geciken
  toplamı ayrı gösterilir.
- Gider ekleme, düzenleme, silme ve kategori ekleme EventLog'a önce/sonra değerleriyle yazılır.

### Tahsilat kuralları (spec 0006)

- **Tahsil etme:** Sahip ve Finans, AKTİF işin BEKLİYOR satırını tahsil tarihi (kurum saat diliminde bugün ya da
  öncesi), tutar (0'dan büyük, en çok satırın tutarı) ve isteğe bağlı notla (en çok 500) işaretler. Planlanan
  ayından önce gelen para da işaretlenebilir.
- **Bölünme (BR-13):** tutar satırdan küçükse satır tahsil edilen tutarı taşır; kalan, aynı ayda ona bağlı yeni bir
  BEKLİYOR satırıdır. İşin toplamı değişmez.
- **Gerçekleşme (BR-6):** tahsil tarihinin ayına yazılır, satırın planlandığı aya değil. İptal edilen işin tahsil
  edilmiş parası gerçekleşmede kalır.
- **Gecikme (BR-5):** AKTİF işin BEKLİYOR satırı, planlandığı ay kurum saat diliminde bitince GECİKTİ görünür;
  gecikme günü, ayın son gününden bugüne geçen gündür (30 Kasım'da 0, 1 Aralık'ta 1).
- **Geri alma (BR-14):** AKTİF işin tahsil edilmiş satırı, geçmiş ayda da olsa yeniden BEKLİYOR olur; tarih, kişi ve
  not silinir. Bölünmüş satırlar birleştirilmez. Kapalı işte tahsilat ve geri alma yoktur.
- **Tahsilat görünümü:** Geciken, Bu ay ve Gelecek yalnız AKTİF işlerin bekleyen satırlarıdır; Tahsil edilen bütün
  işlerindir. Bir satır tek süzgeçte görünür. Satış okur, Görüntüleyici görmez.
- Tahsilat ve geri alma EventLog'a tutar, tarih ve kişiyle yazılır; not yazılmaz (kayıt silinemez).

### Hedef kuralları (spec 0007)

- **Ay hedefi:** kuruşsuz tam sayı, 0 ya da büyük. Boş ay "hedef yok" demektir ve 0'dan farklıdır.
  Geçmiş ay da düzeltilir (BR-14).
- **Toplam:** çeyrek ve yıl hedefi, girilen ayların toplamıdır; hiç ay girilmediyse hedef yoktur. Çeyrekler
  kurumun mali yıl başlangıcına göredir; mali yıl N, N takvim yılındaki başlangıç ayıyla başlar.
- **Elle çeyrek hedefi:** isteğe bağlıdır, yalnız ayların toplamıyla karşılaştırılır; fark uyarıdır, kaydı
  engellemez. Karne her zaman ayların toplamını kullanır.
- **Seçilebilir yıllar:** önceki, içinde bulunulan ve sonraki mali yıl ile kaydı olan yıllar.
- **Gerçekleşme yüzdesi:** gerçekleşme / çeyrek hedefi, tam yüzdeye yarım yukarı yuvarlanır; %100'ü aşabilir.
  Hedef yoksa ya da 0 ise yüzde yoktur ("—").
- **Tarihçe:** değişen her ay ve elle çeyrek için kim, ne zaman, eski ve yeni değer EventLog'a yazılır;
  değişmeyen değer kayıt üretmez.

### Public teklif onayı kuralları (spec 0009)

- **Bağlantı:** yalnız GÖNDERİLDİ durumundaki, süresi geçmemiş teklife oluşturulur; 21 gün geçerlidir. Teklif başına bir etkin
  bağlantı olur: yenisi eskisini iptal eder. İptal her durumda yapılabilir. Bağlantı teklifin sürümünü değiştirmez.
- **Müşteri ne görür:** son gönderilen revizyonu. Hazırlanan yeni revizyonun varlığı söylenir, içeriği gösterilmez.
- **Onay:** yalnız GÖNDERİLDİ, süresi geçmemiş teklifte ve müşterinin gördüğü revizyon hâlâ geçerliyken alınır; REVİZYONDA,
  süresi geçmiş ya da kapalı teklifte nedeni gösterilir. Ad soyad zorunludur (en çok 200 karakter, en az bir harf; denetim karakteri ve yazı yönünü
  değiştiren karakter içeremez).
- **Sonuç:** teklif KAZANILDI olur ve işi varsayılan planla (tek seferlik, içinde bulunulan ay) aynı kayıtta açılır; biri
  kaydolmazsa hiçbiri kaydolmaz. Sahip planı sonra düzenler. Bir teklifin en çok bir onayı olur.
- **Sonrası:** bağlantı süresi dolana ya da iptal edilene kadar onay kaydını gösterir, bir daha onay almaz.
- **Bağlantıyı bilen kişi ayrılınca** (B-45): bağlantıyı oluşturanın hesabı kapanınca, rolü değişince ya da teklif
  devredilince bağlantı kendiliğinden bitmez, çünkü müşterinin elindeki de aynı bağlantıdır. Sahip, kullanıcının panelinde
  onun oluşturduğu ve açık teklifi açan etkin bağlantıları görür, durması gerekeni tek tek iptal eder (o arada yerine
  oluşturulan yeni bağlantı etkilenmez); kapatma, rol ve
  devir pencereleri de bunu söyler.
- Oluşturma, iptal, her görüntüleme ve onay EventLog'a yazılır; görüntüleme ve onayda IP adresi de bulunur (BR-10).

### Excel içe aktarım ve etiket kuralları (spec 0012)

- **Akış:** şablon → yükleme → önizleme → onay → kayıt. Önizleme hiçbir şey yazmaz; onay dosyayı baştan doğrular. Dosyada bir
  hata bile varsa hiçbir kayıt oluşmaz; hatalar satır, sütun ve değerle listelenir (bir yüklemede ilk 200 ve toplam). Bir satırın
  bütün hatalı hücreleri birlikte söylenir; hücre başına bir sorun yazılır.
- **Mükerrer:** daha önce aktarılan satır atlanır; dosya yeniden kaydedilse, sırası değişse ya da satır eklense de. Atlanan satır bugünün kurallarıyla
  yeniden denenmez. Dosyadaki iki aynı teklif ya da gider iki kayıttır. Aktarılan kayıt silinirse ya da satır değişirse satır yeniden aktarılır.
- **Müşteri:** kayıtlı unvan atlanır, kartı değişmez; kayıtlı olmayan unvan dosyada iki kez geçerse hatadır.
- **Açık teklif:** müşteri kayıtlı olmalıdır, kendiliğinden açılmaz. Gönderim tarihi boşsa TASLAK (geçerliliği bugünden önce olamaz), doluysa o gün
  GÖNDERİLDİ olur: gelecekte olamaz, geçerlilik ondan önce olamaz ama bugünden önce olabilir. Numara ve açılış aktarım anınındır.
  Sorumlu boşsa yükleyendir; Satış yalnız kendi adına aktarır. Satırın kimliğine sorumlu da girer: sorumlusu boş aynı
  dosyayı iki ayrı kişi aktarırsa herkes kendi teklifini açar, önizleme satırları yeni sayar; aynı kişi yeniden aktarırsa atlanır (B-49).
- **Gider:** kategori kayıtlı olmalıdır; tekrar boşsa yoktur.
- **Biçim:** tarih `31.12.2026`, `31/12/2026`, `2026-12-31`; tutar `1.234,56`, `1234,56`, `₺` ve `TL` ile. `1.5`, `1,234.56`, `31.12.26` gibi iki
  türlü okunabilen değer hatadır. Hücrenin biçimi başka bir para birimi gösteriyorsa (`$1.000`) tutar hatadır, kur çevrilmez (B-50).
- **Etiket:** müşteri kartında en çok 10 etiket, her biri en çok 30 karakter, virgülsüz; Türkçe büyük/küçük harf farkı aynı etikettir, ilk yazılış kalır.
- Aktarılan teklif ve gider kendi olaylarını, her aktarım ayrıca `import.completed` olayını (tür, eklenen ve atlanan sayısı) yazar.

### Kullanıcı kuralları (spec 0010)

- **Tek kurum:** bir e-posta bütün sistemde tek kullanıcıdır (büyük/küçük harf farkı aynı e-postadır).
  Kullanılan e-posta davet edilince hangi kurumda olduğu söylenmez: "Bu e-posta kullanılamıyor."
- **Durum:** davet edilen kullanıcı parolasını belirleyene kadar DAVET BEKLİYOR'dur ve giremez; sonra
  ETKİN olur. KAPALI kullanıcı giremez, kayıtları ve teklifleri kalır, Sahip yeniden açabilir.
- **Daveti iptal etme** (B-33): Sahip, bekleyen daveti iptal edebilir. Parolasını hiç belirlememiş kullanıcının kaydı
  silinir, bağlantısı biter ve e-postası her kurumda yeniden kullanılabilir. Bir kez giriş açmış kullanıcı silinmez, kapatılır.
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
