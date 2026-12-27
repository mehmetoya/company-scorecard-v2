# Spec 0017 — k6 yük testi

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0017-plan.md`
- Self-critique: done

## Intent
Pilottan önce, ay sonunda herkes aynı anda tahsilat girip karneye bakarken uygulamanın hızlı kaldığını bilmek istiyoruz. Bugün hiçbir
hız hedefi ölçülmüyor: testler doğruluğu kanıtlar, yükü değil. Başarı: her tam doğrulama ay sonu yoğunluğunu gerçekçi veriyle dener, hedef
aşılırsa kırmızı olur ve internete açık sayfanın aşırı isteği yük altında da doğru geri çevirdiğini gösterir. Uygulamayı hızlandırmak ve karne
önbelleği bilerek yapılmıyor; bu iş ölçer.

## Requirements
- R-1: Tam doğrulama (`./scripts/check`) yük testini de koşar; hızlı doğrulama (`--fast`) koşmaz.
- R-2: Test verisi v1 hacmindedir: 5 kurum, kurum başına 10 kullanıcı ve son 12 ayda 2.000 teklif (200'ü açık), 600 iş ve gelir planları, 500 gider,
  12 ay hedefi.
- R-3: Ay sonu yoğunluğu: 50 kullanıcı aynı anda, en az 60 saniye boyunca, rolünün izin verdiği işleri yapar: karneyi ve Teklif Hattı'nı açar,
  tahsilat listesine bakar, Sahip ve Finans tahsilat girer.
- R-4: Karne ve Teklif Hattı'nın her birinde p95 yanıt süresi 2 saniyenin altındadır. Karne süresi önbelleksiz ölçülür.
- R-5: Hız hedefi aşılırsa sonuç CI'da kırmızıdır, geliştirici makinesinde görünür bir uyarıdır (`docs/testing.md`).
- R-6: Beklenmeyen yanıt (5xx, reddedilen giriş ya da tahsilat, içi boş karne) süreden bağımsız olarak her yerde kırmızıdır.
- R-7: Aynı adresten aşırı istek alan public teklif sayfası sınıra kadar yanıt verir, sonrasını 429 ve bekleme süresiyle geri çevirir. Bu sırada başka
  adresteki müşteri ve içerideki kullanıcılar etkilenmez.
- R-8: Test uygulamayı üretimdeki istek sınırlarıyla dener; sınırlar test için gevşetilmez.
- R-9: Test kendi boş veritabanıyla başlar, geliştirme veritabanına dokunmaz ve bitince, kırmızıda ve yarıda kesilince de, geride süreç, container ya
  da veri bırakmaz. Yük verisi başka hiçbir ortamda oluşmaz.
- R-10: Sonuç, hangi hedefin hangi değerle tuttuğunu ya da aşıldığını söyler. Çıktıda ve repoda parola, token ya da bağlantı anahtarı bulunmaz.

## User experience
none — no user interface

## Constraints & out of scope
- Sensitive area: none — ürün kodu, istek sınırları ve para kuralları değişmez; public sınır yalnız dışarıdan sınanır. Hedefin tutması ya da testin
  çalışması için ürün kodunu değiştirmek gerekirse iş durur ve proje sahibine sorulur (R-08).
- Hedeflerin kaynağı brief §10 (karne, public 429), brief §7 (2.000 teklif, 10 kullanıcı) ve spec 0003'tür (Teklif Hattı 2 saniye). Kurum, iş, gider ve
  açık teklif sayıları ile 60 saniye varsayımdır; pilot verisi gelince düzeltilir.
- 800 ms (önbellekli karne) hedefi ölçülmez, çünkü karne önbelleği yoktur; B-54 olarak `specs/backlog.md`'ye yazılır ve önbelleği getiren spec'le açılır.
- Yük testi tam doğrulamayı CI'da en çok 4 dakika uzatır.
- Ölçüm ağ gecikmesini ve üretim donanımını temsil etmez; gerileme yakalar, kapasite sözü vermez.
- Out of scope: karne önbelleği; hız iyileştirmesi; Excel içe aktarımı, projeksiyon ve arayüzün yükü; bağlantı başına günlük sınır ile giriş ve kullanıcı
  sınırlarının aşılması (entegrasyon testleri kanıtlar); üretim ya da pilot ortamına yük; Grafana panosu; dayanıklılık (saatler süren) testi.

## Acceptance criteria
- [ ] AC-1 — `./scripts/check` yük testini koşar ve sonucunu genel sonuca katar; `./scripts/check --fast` koşmaz.
- [ ] AC-2 — Yük başlamadan önce veri hacmi R-2'deki sayılarla doğrulanır; eksikse test kırmızıdır.
- [ ] AC-3 — 50 kullanıcı en az 60 saniye çalışır; karne ve Teklif Hattı'nın p95 süreleri ayrı ayrı 2 saniyenin altındadır ve sonuçta yazar.
- [ ] AC-4 — Bir hız hedefi aşılınca CI koşusu kırmızı olur; aynı koşu geliştirici makinesinde uyarı yazar ve yeşil kalır. İkisi de hedefi ve ölçülen
  değeri gösterir.
- [ ] AC-5 — Tek bir beklenmeyen yanıt (R-6) CI'da ve geliştirici makinesinde kırmızıdır.
- [ ] AC-6 — Yük sürerken bir adres public teklif sayfasına bir dakika içinde 60 istek gönderir: tam 20'si teklifi, 40'ı 429 ve bekleme süresini alır, hiçbiri
  5xx almaz. Aynı dakikada başka adresteki müşteri teklifini görür. Sayılar tutmazsa test her yerde kırmızıdır.
- [ ] AC-7 — Test, uygulamanın varsayılan istek sınırlarıyla koşar; içerideki 50 kullanıcının hiçbiri 429 almaz.
- [ ] AC-8 — Yeşil, kırmızı ve yarıda kesilen koşudan sonra testin süreci, container'ı ve verisi kalmaz; art arda iki koşu aynı sonucu verir ve
  geliştirme veritabanı değişmez.
- [ ] AC-9 — Repo ve test çıktısı parola, token ve bağlantı anahtarı içermez.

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
| Tokens per round: plan check / REVIEW / VERIFY | plan check 197k + 97k |
