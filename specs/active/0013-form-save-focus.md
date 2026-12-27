# Spec 0013 — Formlarda kaydederken klavye odağı (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0013-plan.md`
- Self-critique: done
- Sensitive area: none
- Source: B-47 (`specs/backlog.md`)
- Design: none — düğmenin kaydetme sırasındaki görünüşü pencerelerde bugün kullanılan görünüştür (B-25)

## Intent
Klavye ya da ekran okuyucu kullanan kişi tam sayfa bir formu kaydederken istek başarısız olursa, odak düğmede kalır ve kişi
yerini kaybetmeden yeniden dener. Bugün düğme kaydetme sürerken kapandığı için odak sayfanın başına düşer. Pencereler B-25 ile
düzeldi; bu iş aynı davranışı altı forma getirir.

**Formlar:** teklif (yeni ve taslak düzenleme), revizyon, iş, gelir planı düzenleme, gider ve müşteri kartı (müşteriler sayfasında
ve teklif formunun içinde).

## Changed behavior
- [ ] CB-1 — Altı formun her birinde kaydetme sürerken kaydet düğmesi odağı korur ve o an kullanılamadığını yardımcı teknolojiye
  bildirir.
- [ ] CB-2 — Kaydetme başarısız olunca (sunucu hatası) hata iletisi görünür, odak kaydet düğmesindedir ve düğme yeniden kullanılabilir.
- [ ] CB-3 — Kaydetme sürerken düğmeye yeniden basmak ya da bir alanda Enter'a basmak ikinci istek göndermez.

## Preserved behavior
- [ ] PB-1 — Başarılı kaydetme bugünkü sonucu verir: teklif, revizyon, iş, plan ve gider formu bugünkü sayfasına gider; müşteriler
  sayfası kaydı duyurur, teklif formunun içinde eklenen müşteri seçili gelir.
- [ ] PB-2 — Geçersiz alan varken istek gitmez ve alan hataları görünür.
- [ ] PB-3 — Başarısız kaydetmeden sonra yazılan değerler formda kalır; 400, 409 ve diğer hataların iletileri değişmez.
- [ ] PB-4 — Düğme yazıları değişmez: teklif, iş, plan ve gider formu kaydederken "kaydediliyor" yazısını gösterir; revizyon ve
  müşteri formunun yazısı aynı kalır.

## Out of scope
- Giriş ve parola belirleme sayfaları: "Kimlik ve yetki" hassas alanıdır. B-47 bu iki sayfa için açık kalır.
- Tahsilat penceresi (odağı kendisi geri verir) ve Excel içe aktarım sayfası (hedef kiracı hassas alanı).
- Başarılı kaydetmeden sonra odağın nereye gideceği.
- Tutar, dağıtım ve plan kuralları: bu iş onlara dokunmaz, bu yüzden "Para" hassas alanı sayılmaz. Plan bu kurallardan birini
  değiştirmeyi gerektirirse iş durur ve hassas alan olarak yeniden onaya gelir.

## Definition of Done
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-* (UI: before/after screenshots, agent-captured, judged at SHIP)
- [ ] B-47 narrowed to the sign-in and set-password pages in `specs/backlog.md`
- [ ] Spec moved to `specs/done/` (immutable there)
