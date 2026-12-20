# ADR 0002 — Tek veritabanı, satır bazlı kiracı izolasyonu

- Status: Accepted
- Date: 2026-12-20

## Context
Ürün çok kiracılıdır; kiracılar arası tam izolasyon temel değişmezdir (`docs/domain.md`) ve
kiracı izolasyonu hassas alandır. Segmentte on-prem veya kiracı başına veritabanı talebi beklenmez.

## Decision
Tek PostgreSQL veritabanı kullanıyoruz; kiracıya ait her tablo `tenant_id` taşır ve her entity
`ITenantOwned` uygular. EF Core global query filter, tenant bağlamı olmadan sorguya izin vermez.
v1'de tenant yalnız JWT claim'inden çözülür. Public teklif ucu tenant'ı token'dan çözer (izin
listesindeki tek `IgnoreQueryFilters` kullanımı). Önbellek anahtarları tenant içerir.

## Consequences
- Kazanç: tek şema, tek migration hattı, düşük maliyet; izolasyon tek noktada (filtre) uygulanır.
- Maliyet: filtreyi atlayan tek bir sorgu veri sızdırır. Bu yüzden komşu kiracı test paketi her
  uçta koşar, ham SQL ve filtre atlama mimari testle yasaklanır (Known traps).

## Alternatives considered
- **Kiracı başına şema / veritabanı:** daha güçlü izolasyon, ama migration ve bağlantı yönetimi
  maliyeti bu segment için orantısız.
- **PostgreSQL Row-Level Security:** ikinci bir savunma hattı olarak değerli; v1'de EF filtresi +
  test paketiyle başlıyoruz.

## Revisit triggers
- Bir izolasyon hatası (test dışında) bulunursa → PostgreSQL RLS'i ikinci hat olarak ekle.
- Kurumsal pakette veri yerleşimi veya ayrı veritabanı talebi gelirse.
