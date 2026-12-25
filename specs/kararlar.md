# Karar notları: B-1 … B-7

> Kod yazılmadı. Kayıtlar `specs/backlog.md` içinde açık kalır; karar verilince kod isteyenler `specs/active/` altında
> spec olur, diğerleri kapanır. Tarih: 2026-12-26.
>
> **Büyüklük:** *Yok* kod gerekmez · *Küçük* tek alan, birkaç dosya, migration yok · *Orta* tek spec, migration ve
> birkaç ekran · *Büyük* birden çok spec ya da mevcut kuralın değişmesi.

| Kayıt | Karar | Öneri | Büyüklük | Ne zaman |
|---|---|---|---|---|
| B-1 | Tahakkuk esası | Eklenmesin, nakit esası kalsın | Büyük | Pilot sonunda |
| B-2 | Ay kapanışı kilidi | Şimdilik kilit yok, sıklık ölçülsün | Orta | Pilotun 4. haftası |
| B-3 | Ek hedef metrikleri | Önce yalnız "tahsilat oranı", hedefsiz gösterge | Küçük | v2 planı |
| B-4 | KDV dahil gösterim | Eklenmesin | Orta ya da Büyük | Pilot isterse |
| B-5 | Fiyatlama | Kurum başı sabit ücret | Yok | Satıştan önce |
| B-6 | Public onayın hukuki değeri | Hukuk görüşü alınsın | Görüşe bağlı | **Pilottan önce** |
| B-7 | Sınırlar ve token ömrü | Değerler kalsın, 429'lar izlensin | Yok ya da Küçük | Pilot boyunca |

## B-1 — Tahakkuk (hak ediş) esası kurum parametresi olsun mu?

**Bugün:** gerçekleşme, tahsil edilen paradır ve tahsil gününün ayına yazılır (BR-6). İşin plan satırında yalnız
planlanan ay vardır; "hak edildi" diye bir durum ya da tarih yoktur.

**Seçenekler**
1. **Nakit esası sabit kalsın.** Tek tanım, tek rakam. Hedef ile gerçekleşme aynı şeyi ölçer.
2. **Kurum ayarı olsun.** Hak ediş tarihi girilir, karne seçilen esasa göre hesaplar. Tarihi biri elle girer; bu,
   "gerçekleşme elle girilmez" ilkesini zorlar. Geçmiş hedeflerin hangi esasla konduğu da belirsizleşir.
3. **Planlanan ayı hak ediş sayıp ikinci bir gösterge ekle.** "Bu ay planlanan / tahsil edilen" yan yana durur. Yeni
   veri girişi yoktur, hedef nakitte kalır.

**Öneri:** 1. Pilotta "iş yaptım ama karnede görünmüyor" şikâyeti gelirse önce 3 denensin.

**Etkilenen yerler:** BR-6; `RevenueLine`, `Job.Collect`; `ScorecardReadModel`; karne, hedefler ve tahsilat ekranları.
Seçenek 2'de ayrıca `Organization` ayarı ve migration.

**Büyüklük:** seçenek 2 Büyük, seçenek 3 Küçük.

## B-2 — Geçmiş ay kilitlensin mi?

**Bugün:** geçmiş ay düzeltilebilir. Tahsilatın geri alınması, gider ve hedef değişikliği EventLog'a yazılır (BR-14).
Aylık gider serisini düzenlemek geçmiş ayları da değiştirir.

**Seçenekler**
1. **Kilit yok.** Bugünkü hal; iz EventLog'dadır.
2. **Uyarı.** Geçmiş ayı etkileyen kayıtta "Bu işlem geçmiş ayın rakamını değiştirir" denir; engel yoktur.
3. **Sahip ayı kapatır ve açar.** Kapalı aya yazma reddedilir. Gider serileri kapanan ayda bölünmelidir; geç girilen
   tahsilatın hangi aya yazılacağı da ayrı bir karardır.

**Öneri:** pilotta 1. Dört hafta sonra EventLog'dan geçmiş aya yapılan düzeltmeler sayılsın. Sık ve kazayla oluyorsa
2, kapanmış rakam dışarıya (ortak, banka) veriliyorsa 3.

**Etkilenen yerler:** seçenek 3'te `Job` (tahsil etme, geri alma), `Expense` ve silme, `TargetYear`; kiracı başına
"kapalı aylar" tablosu ve migration; dört yazma ekranı.

**Büyüklük:** seçenek 2 Küçük, seçenek 3 Orta.

## B-3 — Ek hedef metrikleri

**Bugün:** tek metrik tahsil edilen gelirdir. Hedef tablolarında metrik sütunu yoktur.

**Seçenekler**
1. **Yeni iş sayısı.** Açılan işlerden hesaplanır, tanımı nettir.
2. **Tahsilat oranı.** Tahsil edilen / vadesi gelen. Verisi hazırdır; geç gelen para ve planlanan aydan önce tahsil
   edilen satır için kural gerekir.
3. **Marj.** Gider işe bağlanmadığı için iş marjı hesaplanamaz. Yalnız kurumun toplam marjı (net / gelir) çıkar; o da
   nakit esasında aydan aya oynar.
4. **Hepsi için hedef girişi.** Hedefler ekranı metrik sayısı kadar büyür.

**Öneri:** v2'de önce 2, hedefi olmayan bir karne göstergesi olarak. Pilotta kullanılırsa hedef girişi eklensin.
Marj, giderin işe bağlanması kararı verilmeden ele alınmasın.

**Etkilenen yerler:** gösterge için `ScorecardReadModel`, karne sorgusu ve ekranı. Hedef girişi için ayrıca
`MonthTarget`, `QuarterTarget`, tarihçe, Hedefler ekranı ve migration.

**Büyüklük:** gösterge Küçük, hedef girişi Orta, iş marjı Büyük.

## B-4 — KDV dahil gösterim

**Bugün:** bütün tutarlar KDV hariçtir (BR-9) ve ekranlarda, müşterinin onay sayfasında böyle yazar. KDV oranı hiçbir
kayıtta yoktur.

**Seçenekler**
1. **KDV hariç sabit kalsın.**
2. **Kurum tek oran girsin, ekran çarpsın.** Farklı oranlı işlerde ve KDV'siz giderde (maaş gibi) yanlış rakam gösterir.
3. **Oran kayıt başına tutulsun.** Doğru sonuç verir ama ürün muhasebeye yaklaşır; brief bunu kapsam dışı bırakıyor.
4. **Yalnız müşterinin sayfasına bilgi satırı.** Teklifte oran seçilir, "KDV dahil: …" yazılır; karne değişmez.

**Öneri:** 1. Müşteriler onay sayfasında KDV dahil tutarı sorarsa 4. Seçenek 2 önerilmez.

**Etkilenen yerler:** seçenek 4'te `QuoteRevision`, teklif ve revizyon formları, public yanıt ve sayfa, onay kaydı,
migration. Seçenek 3'te bunlara iş, gider, tahsilat ve karne eklenir.

**Büyüklük:** seçenek 4 Orta, seçenek 3 Büyük.

## B-5 — Fiyatlama modeli

**Bugün:** kodda plan, kota ya da ödeme yoktur.

**Seçenekler**
1. **Kurum başı sabit.** Anlatması kolaydır, herkesin davet edilmesini teşvik eder; pilot ölçütü olan "teklifin %80'i
   sistemde" bunu ister. Büyük kurumdan az gelir getirir.
2. **Kullanıcı başı.** Gelir kurumla büyür. Müşteri hesap paylaşmaya yönelebilir; EventLog'daki "kim yaptı" bilgisi
   o zaman değerini kaybeder.
3. **Kullanıcı sayısına göre kademeli kurum ücreti** (örneğin 10 kişiye kadar, 30 kişiye kadar). İkisinin arası.

**Öneri:** pilot ve ilk müşterilerde 1; kurum büyüklükleri belli olunca 3.

**Etkilenen yerler:** kod yok. Seçenek 2 ya da 3 uygulama içinde zorlanacaksa davet ve yeniden açma akışına kullanıcı
sınırı girer (Küçük). Çevrimiçi ödeme ayrı ve ücretli bir servis kararıdır (Büyük).

**Büyüklük:** Yok.

## B-6 — Public onayın hukuki değeri

Bu bölüm hukuki sonuç içermez; yalnız sistemin ne yaptığını ve hukukçuya sorulacakları yazar.

**Sistem bugün ne yapıyor**
- Kurum, müşteriye 21 gün geçerli bir bağlantı iletir. Bağlantıyı bilen herkes teklifi açabilir; sistem kimlik
  doğrulamaz, SMS ya da e-posta kodu istemez.
- Sayfa son gönderilen revizyonu gösterir: teklif no, başlık, tutar (KDV hariç), kapsam notu, geçerlilik.
- Müşteri adını yazar ve "Onaylıyorum" der. Sayfa, bunun "sipariş teyidi olduğunu, e-imza olmadığını" ve adın, zamanın,
  IP adresinin kaydedileceğini yazar (BR-16).
- Kayıtta ad, zaman, IP, revizyon no ve tutar vardır; veritabanı bu kaydın değişmesini ve silinmesini engeller.
- Onay, teklifi KAZANILDI yapar ve iş açar. Müşteriye kopya gönderilmez; bağlantı bitince sayfaya erişemez.

**Hukukçuya sorular**

*Onayın niteliği*
1. Bu onay taraflar arasında sözleşme kurar mı, yoksa ayrıca imzalı bir belge gerekir mi? İşin türü (hizmet, eser,
   mal satışı) cevabı değiştirir mi?
2. "Sipariş teyididir, e-imza değildir" metni yeterli ve doğru mu? Kurumun aleyhine sonuç doğurur mu? Metin nasıl olmalı?
3. Uyuşmazlıkta ad, zaman, IP, revizyon ve tutar kaydı ne ölçüde delil olur? Tarafların önceden delil sözleşmesi
   yapması gerekir mi?
4. Belirli bir tutarın üstünde bu yöntem kullanılmamalı mı? Damga vergisi yönünden dikkat edilecek bir şey var mı?

*Onaylayan kişi*

5. Kişinin müşteri şirketi temsil yetkisi doğrulanmıyor. "Şirketim adına onaylamaya yetkiliyim" beyanı eklenmeli mi?
   Unvan ya da görev alınmalı mı?
6. Bağlantı başkasına iletilmişse ve yetkisiz biri onaylarsa sorumluluk kimde olur? SMS ya da e-posta kodu gerekir mi?
7. Müşteri tüketici olabiliyorsa mesafeli sözleşme, ön bilgilendirme ve cayma hakkı kuralları devreye girer mi?
   Ürün yalnız ticari müşteriyle mi sınırlanmalı?

*İçerik ve sözleşme şartları*

8. Onay, kurumun genel şartlarına ya da ayrı bir sözleşme dosyasına nasıl bağlanmalı? Metnin onay anındaki hali
   saklanmalı mı, ayrı bir onay kutusu gerekir mi?
9. Tutarın KDV hariç gösterilmesi yeterli mi?
10. Onay sonrası müşteriye bir kopya verilmesi gerekir mi? Hangi biçimde?
11. Onaydan vazgeçme ya da düzeltme nasıl ele alınmalı?

*Kişisel veri*

12. Ad ve IP adresi için aydınlatma metni gerekir mi, nerede gösterilmeli? İşlemenin hukuki dayanağı nedir?
13. Bu kayıtlar için veri sorumlusu kurum, biz veri işleyen miyiz? Aramızda hangi sözleşme gerekir?
14. Kayıt değiştirilemez ve silinemez. Bu, silme talebi ve saklama süresiyle nasıl bağdaşır? Süre ne olmalı?
15. Sunucu ya da yedek yurt dışında olursa ek yükümlülük doğar mı?

*Bizim sorumluluğumuz*

16. Kurumla aramızdaki sözleşmede onayın değeri hakkında neyi üstlenmemeli, neyi açıkça yazmalıyız?

**Seçenekler (görüşten sonra)**
1. Bugünkü metin kalır.
2. Metin düzeltilir; yetki beyanı ve aydınlatma metni eklenir.
3. Şartlar dosyası onaya bağlanır, onaylanan metnin özeti kayda girer, müşteriye kopya verilir.
4. Onaya SMS ya da e-posta kodu veya nitelikli e-imza eklenir (ücretli servis gerekir).

**Öneri:** pilottan önce görüş alınsın; gelene kadar bugünkü metin değişmesin ve kurumlara "imzalı sözleşme yerine
geçer" denmesin.

**Etkilenen yerler:** `web/src/public/ApproveStep.tsx` ve metinleri; `QuoteApproval`, `ApprovePublicQuote`; seçenek 3 ve
4'te migration (yeni alan; eski onay kayıtları değişmez).

**Büyüklük:** seçenek 2 Küçük, seçenek 3 Orta, seçenek 4 Büyük.

## B-7 — İstek sınırları ve token ömrü

**Bugün** (hepsi yapılandırmadan değişir, kod gerekmez)

| Sınır | Değer | Ayar |
|---|---|---|
| Public sayfa, IP başına | 20 / dk | `PublicQuotes:IpPermitLimit`, `IpWindow` |
| Public sayfa, bağlantı başına | 200 / gün | `PublicQuotes:KeyPermitLimit`, `KeyWindow` |
| Onay, bağlantı başına | 5 / saat | `PublicQuotes:ApprovalPermitLimit`, `ApprovalWindow` |
| Giriş ve tek kullanımlık bağlantı, IP başına | 10 / dk | `Auth:LoginPermitLimit`, `Auth:LoginWindow` |
| Hesap kilidi | 5 hatalı giriş, 15 dk | `Auth:MaxFailedAttempts`, `Auth:LockoutDuration` |
| İç API, kullanıcı başına | 300 / dk | `Api:UserPermitLimit`, `Api:UserWindow` |
| Access token | 15 dk | `Jwt:AccessTokenLifetime` |
| Oturum | 14 gün | `Jwt:RefreshTokenLifetime` |

**Seçenekler**
1. **Değerler kalsın, pilotta izlensin.**
2. **Şimdiden gevşet.** Meşru kullanıcı kesilmez, ama anahtar ve parola denemesine karşı koruma zayıflar.
3. **Access token'ı kısalt** (örneğin 5 dk). Rolü değişen ya da kapatılan kullanıcının erişimi daha çabuk düşer; yenileme
   isteği üç katına çıkar.

**Öneri:** 1. Haftada bir `SecurityEvent` log'unda `LimitReached` satırlarına bakılsın. Gerçek bir müşteri kesildiyse
yalnız o sınır iki katına çıkarılsın. En olası aday, aynı ofisten çok kişinin giriş yaptığı IP başına 10 giriştir.
Token ömrü değişmesin: hassas kullanıcı işlemleri 15 dakikayı zaten beklemiyor.

**Eksik:** giriş ve iç API sınırına takılan istek bugün ayrı bir kayıt bırakmaz, yalnız public uçlar bırakır (B-34).
Pilotta bunlar da ölçülecekse sayaç eklemek Küçük bir iştir.

**Ön koşul:** uygulama ters vekil arkasındaysa `ReverseProxy:TrustedProxies` doldurulmadan bu ölçüm anlamsızdır; bütün
istemciler tek IP görünür (B-13).

**Büyüklük:** değer değiştirmek Yok, ölçüm Küçük.
