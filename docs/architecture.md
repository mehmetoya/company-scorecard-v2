# Architecture

## System overview

Şirket Karnesi tek deploy edilen bir **modüler monolittir**: .NET 10 backend Clean Architecture
katmanları (Domain → Application → Infrastructure → Api) ve Application içinde feature klasörleri,
CQRS ile; React SPA önyüz; PostgreSQL tek veritabanı + satır bazlı kiracı izolasyonu; Redis karne
önbelleği. Seçimin gerekçesi: kurum başına ≤10 kullanıcı, ≤2.000 teklif/yıl — servislere bölmenin
operasyon maliyeti hiçbir şey kazandırmaz (ADR 0001). Kiracı modeli: ADR 0002.

## Modules / components and ownership

| Module | Single responsibility | Owns |
|---|---|---|
| `Scorecard.Domain` | Zincir kuralları: revizyon salt-ekleme, teklif/iş/satır durum makineleri, dağıtım ve yuvarlama (BR-12/13), hedef sürümleme ve roll-up, `Money`, `Period` | Entity'ler, value object'ler, domain kuralları |
| `Scorecard.Application` | CQRS komut ve sorguları, feature klasörleri halinde; pipeline: doğrulama → RBAC → tenant bağlamı → telemetri → (sorgularda) önbellek | Use case'ler, port arayüzleri (`ITenantContext`, `ICacheInvalidator`, `TimeProvider` kullanımı) |
| `Scorecard.Infrastructure` | EF Core/PostgreSQL, Redis, e-posta, Excel okuma (kendi akış okuyucusu) ve şablon yazma (ClosedXML), OpenTelemetry | Şema, migration'lar, önbellek anahtar fabrikası (`CacheKeys`) |
| `Scorecard.Api` | İç API: JWT kimlik doğrulama, uçlar, ProblemDetails, rate limit, composition root | HTTP sözleşmesi |
| `Scorecard.PublicQuotes` | Bağlantı anahtarıyla girişsiz teklif görüntüleme ve onay (spec 0009); aynı process'te `/public/*`, kendi rate limit politikası, JWT şeması yok | Public uç sözleşmesi |
| `web/` | React SPA (6 ekran) iç API'yi çağırır; ayrı kökteki müşteri sayfası (`/onay`) yalnız `/public/*` uçlarını | Arayüz durumu |

Application feature klasörleri: `Customers`, `Quotes`, `PublicQuotes` (girişsiz görüntüleme ve onay), `Jobs` (RevenueLine dahil), `Expenses`,
`Targets`, `Scorecard` (yalnız okuma), `Identity`/`Tenancy`, `EventLog`, `Digest` (haftalık e-posta). Excel içe aktarımı ayrı feature değildir:
her tür kendi klasöründedir (`ImportCustomers`, `ImportQuotes`, `ImportExpenses`), ortak akış `Common/Import`'tadır (spec 0012).

Komutlar: `OpenQuote`, `AddRevision`, `CloseQuote`, `RecordCollection`, `UpdateTarget`, …
Sorgular: `GetScorecard`, `GetPipeline`, `GetRevenuePlan`, …

Web rotaları ve rol tablosu (`web/src/sections.ts`, rol matrisi `docs/security.md`): `/` Karne
(dört rol), `/teklifler`, `/musteriler` ve `/isler` (Sahip, Satış, Finans; teklif ve müşteri
yazan ekranlar — `/teklifler/yeni`, `/teklifler/:id/duzenle`, `/teklifler/:id/revizyon` — yalnız
Sahip ve Satış; iş yazan ekranlar — `/isler/yeni`, `/isler/:id/plan` — yalnız Sahip; `/isler/tahsilat` bölümün
üç rolüne açıktır, Satış yalnız okur),
`/giderler`, `/giderler/yeni` ve `/giderler/:id/duzenle` (Sahip, Finans),
`/musteriler/ice-aktar` ve `/teklifler/ice-aktar` (Sahip, Satış), `/giderler/ice-aktar` (Sahip, Finans),
`/hedefler` ve `/ayarlar` (Sahip; Ayarlar bugün kullanıcı yönetimidir); `/giris`, `/davet` ve
`/parola-sifirla` anonim (bağlantı anahtarı adresin `#` parçasında, spec 0010). Rolün göremediği bölüm "erişiminiz yok" sayfası
gösterir, görebildiği ama henüz yapılmamış bölüm karneye yönlendirir. Açık sayfada bir okuma 403
alırsa `AuthProvider` `/api/me`'yi yeniden okur; rol değişmişse aynı sayfa gösterilir.

`/onay` (spec 0009) bu tablonun dışındadır: `web/src/Root.tsx` yola bakar ve yalnız `web/src/public` uygulamasını yükler. Orada
oturum, iç API çağrısı ve iç ekran kodu yoktur; anahtar adresin `#` parçasından okunur (`docs/security.md`).

## Communication rules

- Feature'lar arası çağrı yalnız Application'ın public komut ve sorgularıyla yapılır.
- `CloseQuote` (KAZANILDI) işi ve gelir planı satırlarını aynı transaction içinde açar. v1'de mesaj kuyruğu yoktur.
  Yol: `Application/Common` içindeki `IWonQuoteJobs` portu (`Quotes`, `Jobs` tiplerini görmez). Port kaydetmez,
  işi, satırları ve olayı ortak DbContext'e ekler; teklifle tek `SaveChanges`'ta yazılırlar. Aktörü
  parametre alır, böylece girişsiz onay da (BR-16) aynı yoldan geçer.
- Tahsilat, gider ve hedef yazan her komut ilgili dönemin önbellek anahtarlarını `ICacheInvalidator` ile düşürür. Teklif hattı ve karnedeki açık hat toplamı önbelleğe alınmaz (tazelik > hız); ikisi aynı sorgu tanımını (`OpenQuotes`) okur. Önbellek henüz yoktur (spec 0006 onu kapsam dışı bıraktı): karne her istekte veritabanından hesaplanır, anahtar düşürme önbelleği getiren spec'le gelir.
- `web/` API'yi yalnız HTTP ile çağırır: iç ekranlar `/api/*`, müşteri sayfası yalnız `/public/*`. Tutarla hesap yapmaz.
  İstisna: kaydedilmemiş girişin canlı önizlemesi (`BigInt` kuruş); kayıtlı toplamlar API'den gelir (spec 0007).
- **Kiracının bağlantıdan çözülmesi (spec 0009):** public istekte JWT yoktur. `PublicLinkLookup` anahtarın özetini kiracı
  filtresi olmadan arar (kural 4'ün tek izinli kaydı), bulduğu kiracıyı isteğe ait `LinkTenant`'a yazar; `ITenantContext`
  oturumu değil onu kullanır ve rol taşımaz. Sonraki her sorgu olağan kiracı filtresinden geçer. Bağlantı bulunmazsa 404
  döner, başka sorgu çalışmaz.
- **Girişsiz onay:** `ApprovePublicQuote` kazanılan teklifi, onay kaydını, işi (`IWonQuoteJobs`, varsayılan plan) ve olayları
  tek `SaveChanges`'ta yazar. Bağlantı satırı da güncellenir (`xmin`): onay sürerken iptal edilen bağlantının onayı kaydolmaz.
  Aktör `Guid.Empty`'dir; IP adresi olayda ve onay kaydındadır.
- **EventLog salt-eklemedir:** uygulama yalnız ekler; veritabanında `event_log` tablosundaki
  `UPDATE`, `DELETE` ve `TRUNCATE` bir trigger ile reddedilir ("event_log is append-only"), yani
  uygulama hatası ya da elle yazılan SQL de kaydı değiştiremez. Aynı koruma `quote_approvals` (müşteri onayı)
  tablosunda da vardır (spec 0009). Olay, değişikliği yapan komutla aynı
  `SaveChanges`'ta yazılır: biri kaydolmazsa ikisi de kaydolmaz.
- **Eşzamanlılık (teklif):** `Quote` PostgreSQL `xmin` sütununu sürüm (`Version`) olarak taşır.
  Teklifi değiştiren her komut istemcinin okuduğu sürümü gönderir; sürüm tutmazsa ya da iki istek
  yarışırsa kaybeden 409 `quote_changed` ("Teklif bu arada değişti; …") alır, hiçbir şey yazılmaz.
  Revizyon eklemek de teklifin satırını günceller; bu yüzden iki paralel revizyondan yalnız biri
  kaydolur.
- **Hedefler (spec 0007):** `target_years` kurum ve mali yıl başına bir satırdır, sürümü `xmin`'dir; altında 12
  `month_targets` ve 4 `quarter_targets` satırı durur (tutar null = hedef yok; satır boşalır, silinmez). Yılın
  tamamı tek komutla kaydedilir ve yıl satırı her değişiklikte yeniden yazılır; sürüm tutmazsa ya da iki
  ilk kayıt yarışırsa (benzersiz indeks) kaybeden 409 `targets_changed` alır. Tarihçe ayrı tablo değildir:
  EventLog'daki `target.changed` olaylarıdır, varlık kimliği ay ya da çeyrek satırının kimliğidir. Karne yalnız
  `month_targets`'ı okur. Önbellek henüz yoktur; geldiğinde hedef kaydı da ilgili anahtarları düşürür.
- **Teklif numarası sayacı:** `quote_sequences` (kiracı, yıl) satırı tek koşullu
  `ExecuteUpdate(Last + 1)` ile artar ve yeni değer aynı kısa transaction'da okunur; yılın ilk
  satırı benzersiz indeksle eklenir, çakışan ekleme artırmaya döner. Paralel açılışlar ayrı numara
  alır. Teklif sayaçtan sonra ayrı kaydedilir: kayıt başarısız olursa o numara boş kalır, bir daha
  verilmez.
- **Excel içe aktarımı (spec 0012):** önizleme ve kayıt aynı okumadır (`ImportRun`): hücreleri oku → satırın anahtarını bul →
  kayıtlı olanı atla → bugüne ve kurumun kayıtlarına bağlı kuralları kalan satırlarda dene. Hücresi hatalı satır da bu kurallardan geçer
  (hatalı hücrenin değeri olmadan), böylece bütün sorunlar birlikte listelenir. Bir hata varsa hiçbir şey yazılmaz.
  Kayıt tek transaction'dır, önce kurum satırını kilitler (kullanıcı yönetimiyle aynı ilk kilit) ve her şeyi kilidin içinde baştan
  yapar: ikinci onay bekler, sonra satırları atlar. Kilit sırası kurum → `quote_sequences`'tır; numaralar tek artışla alınır ve
  kayıt geri alınırsa onlar da geri döner. Teklif ve gider satırı `import_key` taşır (değerlerin ve dosyadaki kaçıncı aynı satır
  olduğunun SHA-256 özeti, kiracıda benzersiz); müşteride anahtar unvandır. Elle araya giren aynı müşteri unvanı 409
  `import_changed` verir. Dosya saklanmaz.
- **İş sayacı:** `job_sequences` kiracı başına tek satırdır (yıl yok), aynı koşullu artışla. `JobNumbers` kendi
  kısa ömürlü DbContext'ini kullanır: ortak DbContext'te kaydetseydi kapanan teklifi işi olmadan yazardı.
- **Eşzamanlılık (iş):** `Job` de `xmin` sürümü taşır; eski sürüm ya da yarış 409 `job_changed` alır. Bir
  teklifin tek işi `(tenant_id, quote_id)` benzersiz indeksiyle korunur; kaybeden 409 `job_exists` alır.
- **Süresiz planın uzaması:** arka plan işi yoktur. İşin ayrıntısı okunurken `IOpenEndedPlans.ExtendAsync` kiracının
  ufku eksik işlerini kendi DbContext'inde uzatır (`Job.PlannedThrough` son planlanan aydır) ve sürüm denetimiyle
  kaydeder; yarışı kaybeden yeniden okur, çift satır oluşmaz. Beş deneme de kaybedilirse okuma eldeki planla
  yanıt verir ve `OpenEndedPlansShort` uyarısı (EventId 5000; kurum kimliği, kalan iş sayısı) loglanır. İş listesi uzatmaz. Planların toplamını okuyan her
  yeni sorgu önce bunu çağırır.
- **Karne okuması (tahsilat):** `ScorecardReadModel` tahsil edilen ve bekleyen satırları tek sorguda okur; araya giren
  tahsilat aynı satırı hem gerçekleşmiş hem gecikmiş saydırmaz. `OpenRevenueLines` AKTİF işlerin bütün aylardaki
  bekleyen satırlarıdır; geciken ve ileri aylar ondan süzülür.
- **Varsayılan gider kategorileri:** başlangıç listesi yalnız veritabanındadır:
  `add_default_expense_categories` işlevi `organizations` üzerindeki `AFTER INSERT` tetikleyicisiyle çalışır.
  Kurum hangi yoldan açılırsa açılsın kategorileri aynı transaction'da gelir.
- **Eşzamanlılık (gider):** teklifle aynı `xmin` sürümü; eski sürümle düzenleme ya da silme 409
  `expense_changed` alır, hiçbir şey yazılmaz.
- **Gider okuma:** gider listesi, karne ve projeksiyon giderleri tek sınıftan (`ExpenseSchedule`) okur; bir giderin
  hangi ayda sayıldığına yalnız `Expense.OccursOn` karar verir.
- **Projeksiyon** (`GET /api/scorecard/projection`) karneden ayrı bir sorgudur. Okumadan önce süresiz işlerin planını
  `IOpenEndedPlans` ile ufka kadar uzatır; hesap `CashProjection` içinde, veritabanından bağımsızdır.
- **Kullanıcı yönetimi kilit sırası (spec 0010):** kullanıcıyı değiştiren her komut önce kurum satırını,
  sonra kullanıcı satırını kilitler; veritabanından çağıranın hâlâ etkin Sahip olduğunu (değilse 403)
  ve access token'ının oturumunun sürdüğünü (sürmüyorsa 401) doğrular. "En az bir etkin Sahip" kuralı bu kilidin içinde sayılır. Bağlantıyla
  parola belirleme de önce kurum satırını kilitler: kişinin oluşturduğu bağlantıları, yani başka
  kullanıcıların satırlarını da siler. Birbirinin bağlantısını kullanan iki Sahip bu yüzden sıraya
  girer; ortak kilit olmasa kilitlenirdi. İsteğin kiracısı yoktur; transaction, bağlantının bulduğu
  kullanıcının kiracısıyla açılan bağlamda koşar.
- **Oturum açma ile yarış:** refresh token, kullanıcının `SecurityStamp`'i okunduğu andakiyle aynıysa ve
  hesap kapalı değilse yazılır. Rol değişikliği, kapatma ve parola belirleme damgayı değiştirir ve
  refresh token'ları iptal eder; o sırada süren giriş ya da yenileme oturum bırakmaz.

## Forbidden dependencies (make them testable)

Mimari testler (ArchUnitNET) bunları `scripts/check` içinde doğrular:

1. `Scorecard.Domain` başka hiçbir projeye ve EF Core, ASP.NET Core, Redis paketlerine referans vermez.
2. `Scorecard.Application` yalnız `Scorecard.Domain`'e referans verir; `Scorecard.Infrastructure`'a vermez.
3. `Scorecard.PublicQuotes`, `Scorecard.Api`'nin kimlik ve kullanıcı tiplerine referans vermez; yalnız public teklif görüntüleme ve onay komutlarını çağırır.
4. Kiracıya ait her entity `ITenantOwned` uygular. `IgnoreQueryFilters`, `FromSqlRaw`, `ExecuteSqlRaw` yalnız isimli izin listesinde kullanılır; listede tek kayıt: public bağlantı araması (`PublicLinkLookup`; tenant bağlantıdan çözülür, spec 0009). İstisna: kimlik deposu
   (`AppUser`, `RefreshToken`, `LoginThrottleEntry`) filtresizdir — giriş, kiracı bilinmeden e-postayla
   aranır. Yalnız `Infrastructure/Identity` okur; okuma yalnız e-posta, kullanıcı kimliği (kiracıyla
   birlikte), token hash'i, token zinciri (aynı token'dan) ya da e-posta hash'i ile yapılır.
   Teklif devri için (spec 0004) `UserDirectory.AssignableAsync` çağıranın kiracısındaki etkin Sahip ve
   Satış kullanıcılarını, kiracı koşulu açıkça yazılarak okur; kimlik, ad ve rol döner, e-posta dönmez.
   İçe aktarım (spec 0012) dosyadaki sorumlu e-postalarını aynı kişiler içinde arar (`AssignableByEmailAsync`, kiracı koşullu); yalnız kimlik döner.
   Yükleyenin kendi e-postası kimliğiyle okunur (`OwnNormalizedEmailAsync`, B-49).
   Spec 0010 iki biçim ekler: kurumun kullanıcı listesi ve yönetimi (kiracı koşulu her sorguda açıkça
   yazılır) ve tek kullanımlık bağlantının anahtar hash'i (anonim; kiracı bulunan kullanıcıdan gelir).
   Günlük temizlik (`IdentityCleanup`, spec 0011) satırları yalnız sürelerine göre siler, içeriğini okumaz.
   `LoginThrottleEntry` kiracı taşımaz (var olmayan e-postalar için de tutulur, spec 0002). Mimari
   test bu üç tipi adıyla ayırır.
5. Bir feature başka bir feature'ın iç tiplerine (handler, entity yapılandırması) referans vermez.
6. Önbellek anahtarı yalnız `CacheKeys` fabrikasıyla ve tenant içerecek şekilde üretilir.

## Deliberately out of scope

v1 dışı: muhasebe entegrasyonu (Paraşüt/Logo — v2), çoklu para birimi (v3), teklif PDF'i (v2),
aktivite/görev takibi, dış API (v2), SSO (v2), bildirimler (v2), alt alan adıyla tenant çözümleme (v2),
tahakkuk esası, mesaj kuyruğu, mikroservisler, on-prem. Mobilde yalnız karne ekranı ve müşterinin onay sayfası (`/onay`) responsive;
giriş ekranları masaüstü.
