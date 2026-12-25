# Security

> Her plan ve review'ın uyması gereken temel kurallar. Kaynak: brief §9 + bootstrap kararları.
> Hassas alanlar: `docs/domain.md` "Sensitive areas".

## Secrets
- Secrets never enter the repo, specs, prompts, or chat. `.env` is gitignored; provide `.env.example`.
- Agents never print secret values, even when debugging.
- Geliştirmede `dotnet user-secrets`, ortamlarda ortam değişkenleri. Ortam konfigürasyonları ayrıdır.

## Input & output
- Her komut ve sorgu FluentValidation'dan geçer (pipeline'ın ilk adımı). Sorgular parametreli (EF Core); ham SQL yalnız izin listesinde.
- Güvenlik başlıkları: HSTS, sıkı CSP, `frame-ancestors 'none'`, `X-Content-Type-Options: nosniff`, public uçlarda `Referrer-Policy: no-referrer`. Her yerde TLS.
- CORS yalnız SPA origin'ine izin verir.
- Hatalar ProblemDetails; production'da hata detayı, stack trace, SQL dönmez (`docs/conventions.md`). Okunamayan istek (bozuk JSON, biçimsiz kimlik) her ortamda 400 `bad_request` alır, ayrıntı taşımaz.
- Başka kiracının kaynağı her uçta **404** döner (403 değil) — BOLA/IDOR.
- Excel içe aktarımı: yalnız `.xlsx`, ≤5 MB, ≤5.000 satır; içerik doğrulanır; formül hücreleri metin olarak saklanır (formül enjeksiyonu).
- Log'a ve izlere parola, token, tam e-posta yazılmaz; public token URL'de maskelenir.

## AuthN / AuthZ
- **Varsayılan: reddet.** Her uç kimlik doğrulama ister; istisnalar yalnız `Scorecard.PublicQuotes` (`/public/*`, token ile) ve `/api/auth/*` (giriş, yenileme, çıkış; tek kullanımlık bağlantıyı açma ve parola belirleme).
- **Tenant çözümleme:** v1'de yalnız JWT claim'i. Kiracı bağlamı olmadan sorgu çalışmaz (EF global filtre).
- **Parola:** Identity varsayılan hash'i (PBKDF2-SHA512); en az 10 karakter, karakter türü zorunluluğu yok (NIST 800-63B).
- **Access token:** JWT, 15 dk, istemcide bellekte. `ses` alanı `SecurityStamp`'in kısa özetidir (damganın kendisi token'a yazılmaz).
- **Refresh token:** `HttpOnly; Secure; SameSite=Strict` cookie; DB'de yalnız SHA-256 hash. Her giriş bir zincir (aile) açar; zincirin ömrü girişten 14 gün, yenileme uzatmaz. Her yenilemede rotasyon. Kullanılmış token 30 sn içinde yeniden gelirse (aynı tarayıcıda iki sekme) zincire kardeş token verilir; sonra gelirse yeniden kullanımdır: zincirin bütün token'ları iptal, güvenlik olayı. Çıkış zinciri iptal eder (spec 0002). Yenileme çerez ister: tarayıcı site verisini tümden engelliyorsa çerez de saklanmaz ve oturum access token'ın süresiyle biter.
- **Çıkış başarısız olursa:** istemci bu cihazda oturumu kapatır ve "bu cihazda çıkıldı" bayrağını saklar (anahtar değil); açılışta yenileme yapılmaz, çıkış yeniden denenir.
- **Hesap kilidi:** 5 başarısız girişte 15 dk; sayaç e-posta hash'ine göre tutulur, var olmayan e-posta için de aynı işler (hesabın varlığı sızmaz); kilit sırasındaki denemeler süreyi uzatmaz; başarılı giriş sayacı sıfırlar. Hatalar ve henüz sonuçlanmamış denemeler ayrı sayılır, toplamları 5'i aşamaz: kilidi yalnız gerçek hatalar oluşturur, paralel istekler de fazladan parola deneyemez. Yer yalnız süren denemelerle doluysa istek en çok 5 sn bekler, sonra 409 `login_busy` alır (kilit değildir; her e-posta için aynı). Kapanmamış deneme (çöken süreç) yerini, o e-postadaki son kayıtlı hareketten 15 dk sonrasına kadar tutar; yer alan ya da kapanan her deneme süreyi yeniden başlatır, `login_busy` ile reddedilen başlatmaz (spec 0011). Eşikler `Auth:` yapılandırmasından (B-7).
- **Kimlik deposu temizliği:** açılışta ve sonra günde bir (`Auth:CleanupInterval`) süresi dolmuş yenileme anahtarları ile 15 dakikadan eski giriş sayaçları silinir. Süren zincirin kullanılmış anahtarları kalır, yeniden kullanım tespiti bozulmaz. Biten kilit 15 dk daha tutulur; sayacı silindikten sonra gelen girişte açılma olayı yazılmaz, çünkü satırda yalnız e-posta özeti vardır (spec 0011).
- **Kullanıcı bağlantıları (spec 0010):** davet (7 gün) ve parola sıfırlama (24 saat); 256-bit rastgele anahtar, DB'de yalnız SHA-256 hash'i; kullanıcı başına tek bağlantı, tek koşullu `UPDATE` ile tek kullanım. Anahtar yalnız oluşturan isteğin yanıtında döner, adresin `#` parçasında taşınır (tarayıcı sunucuya göndermez) ve sunucuya istek gövdesinde gider; log'a, EventLog'a, önbelleğe yazılmaz. Bağlantı, onu oluşturan Sahip'in yetkisiyle yaşar: kişi etkin Sahip olmaktan çıkınca ya da parolası bağlantıyla yeniden belirlenince oluşturduğu bütün açık bağlantılar aynı transaction'da silinir. Böylece çalınmış oturumla üretilen bağlantı parola sıfırlamadan sonra yaşamaz; kişinin gerçek bekleyen davetleri de biter, bu kabul edildi: Sahip onları yeniden oluşturur. O anda kullanılan bağlantı ya değişiklikten önce biter ya da 404 alır. Bilinmeyen, dolmuş, kullanılmış ve silinmiş bağlantı aynı 404 yanıtını alır. Bağlantıyla parola belirlemek hesap kilidini kaldırır: hatalar ve kilit sıfırlanır, süren denemeler sayılı kalır, satır silinmez.
- **Oturumların iptali (spec 0010):** rol değişikliği, kapatma ve parola belirleme kullanıcının bütün refresh token'larını iptal eder; eldeki access token en geç 15 dk'da düşer. Kullanıcı yönetimi bunu beklemez: her yazmada çağıranın hâlâ etkin Sahip olduğu (değilse 403) ve token'ın `ses` özetinin güncel damgaya uyduğu (uymuyorsa ya da alan yoksa 401 `session_expired`) veritabanından doğrulanır. Böylece çalınmış bir access token, parola sıfırlandıktan sonra bağlantı üretemez. Damga kişinin bütün oturumları birlikte bitince değişir; tek oturumun çıkışı ya da yakalanan yenileme tekrarı onu değiştirmez, o oturumun access token'ı 15 dk'sı dolana kadar geçer (B-39). Süren oturum 401'den sonra sessizce yenilenir. Kapalı ya da davet bekleyen hesap doğru parolayla da yanlış parola yanıtını alır, hash maliyeti aynıdır.
- **Güvenlik olayları:** hesap kilidi, kilidin açılması, token yeniden kullanımı — `SecurityEvent` (EventId 4000) log kaydı: zaman, kurum, kullanıcı, tür; parola, token, e-posta yok.
- **RBAC** pipeline'da zorunlu; matris (v1):

| Rol | Teklif | İş / Gelir | Gider | Hedef | Karne | Kullanıcılar |
|---|---|---|---|---|---|---|
| Sahip | tümü | tümü | tümü | yaz | tümü | tümü |
| Satış | kendi teklifleri | okuma | — | — | okuma | — |
| Finans | okuma | tahsilat işler | tümü | — | okuma | — |
| Görüntüleyici | — | — | — | — | okuma | — |

- **Hedef:** `/api/targets` (okuma, yazma ve tarihçe) yalnız Sahip'indir. Diğer roller çeyrek hedefini,
  yüzdesini ve aylık hedefi yalnız karnede görür (spec 0007).
- **Teklif devri (spec 0004):** atanabilir kullanıcı listesini (kurumun Sahip ve Satış kullanıcıları: kimlik, ad, rol) yalnız Sahip okur; diğer roller 403 alır. Karnedeki açık hat toplamını dört rol de kurumun tamamı için görür; teklif satırı karneye gitmez.
- **İş yazma yalnız Sahip'indir** (açma, plan, bitirme, tamamlama, iptal; spec 0005). Tek istisna: teklifi
  KAZANILDI ile kapatan Satış'ın işi, teklifi kapatma yetkisiyle açılır.
- **Tahsilat yazma Sahip ve Finans'ındır** (işaretleme ve geri alma; spec 0006); Satış yalnız okur.
- **Karnedeki gider:** Satış ve Görüntüleyici Giderler'i göremez; karnede yalnız toplamları (ay gideri, kategori
  dağılımı, projeksiyon) görür. Karne uçları gider açıklaması döndürmez (spec 0008).
- **Public teklif bağlantısı:** 256-bit rastgele token, DB'de yalnız SHA-256 hash'i; tek teklife bağlı; ömür 21 gün; onaydan sonra salt okunur; görüntüleme ve onay IP + zaman damgasıyla EventLog'a; onay kaydı değiştirilemez (BR-10, BR-16).
- **Rate limit** (konfigürasyondan, pilotla kalibre edilir; aşımda 429 + `Retry-After`):

| Uç | Limit |
|---|---|
| Public uç | IP başına 20 istek/dk; token başına 200 istek/gün |
| Public onay POST'u | token başına 5 istek/saat |
| Login | IP başına 10 istek/dk + hesap kilidi |
| Bağlantı açma ve parola belirleme (`/api/auth/link`, `/api/auth/password`) | Login ile aynı sayaç: IP başına toplam 10 istek/dk |
| İç API | kullanıcı başına 300 istek/dk — henüz yapılmadı (B-33) |

- **Güvenlik olayları** EventLog'a: başarısız girişler, yetki ihlali denemeleri, public uç anomalileri (A09).

## Dependencies
- Yeni paket plan'da gerekçesiyle yazılır; plan onayı paketin onayıdır.
- Kontrol: lisans MIT / Apache-2.0 / BSD (ticari veya copyleft lisans yok), bakım durumu (son 12 ayda sürüm), bilinen CVE.
- `dotnet list package --vulnerable` ve `pnpm audit --prod` full profilde koşar (ağ gerektirir).

## Review lens
Security is a mandatory dimension of every independent review (see `prompts/review.md`), not a
separate afterthought phase.
