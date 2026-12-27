# ADR 0003 — Aynı anda iki iş, her biri kendi worktree'sinde

- Status: Accepted
- Date: 2026-12-27

## Context
Proje sahibi aynı anda iki iş yürütmek ister. Tek çalışma klasöründe ikinci iş, birincisi onay ya da test beklerken bile
başlayamaz: klasörde aynı anda tek branch açıktır, uygulamanın portları ve geliştirme veritabanı da tektir. Kararları tek
kişi verir; iki işin sorularının karışmaması gerekir.

## Decision
En çok iki işi aynı anda yürütüyoruz: her iş, proje klasörünün yanındaki kendi git worktree'sinde, kendi portları ve
geliştirme veritabanıyla çalışır; ikisini tek ana oturum yönetir. Kuralın kendisi `docs/git.md` içindedir
("Two jobs at once"). Bu karar, rol belgesindeki "her iş için yeni oturum" kuralına bir istisnadır; bağımsız inceleme
kuralı değişmez.

## Consequences
- Kazanç: bir iş kapıda beklerken öbürü ilerler; dosyalar, migration'lar ve veriler karışmaz; ana klasör her zaman temiz `main`'dir.
- Kazanç: tek iş yürütürken ek ayar gerekmez: iş kendi worktree'sinde, varsayılan portlar ve veritabanıyla çalışır.
- Maliyet: ortak kod dosyası, ortak hassas alan ya da iki migration varsa ikinci iş bekler. İki arayüz işi çoğu zaman
  `web/src/strings.tr.ts` yüzünden çakışır.
- Maliyet: ikinci giren iş `main`'i merge eder ve tam kontrolü yeniden koşar.
- Maliyet: kuralı bir betik zorlamaz, ana oturum uygular; denetim sonucu planda yazılı olduğu için inceleme görür.
- Maliyet: worktree'yi kapatan komut veritabanını siler; yanlış proje adı yanlış veriyi siler. Bu yüzden ad komutta her zaman yazılır.

## Alternatives considered
- **Tek klasörde sıra:** en basiti ve bugünkü düzen; ikinci iş birincinin beklemelerinde de durur, istenen tam olarak budur ve karşılanmaz.
- **İki ayrı klon:** dosyaları aynı ölçüde ayırır; ama branch'ler ve fetch'ler iki kez tutulur, `git worktree list` açık işleri
  tek yerden gösteremez ve aynı branch iki klonda açılabilir.
- **İki ayrı ana oturum:** her oturumun bağlamı küçük kalır; ama çakışma denetimini, birleştirme sırasını ve aynı anda tek tam
  kontrolü gözeten kimse olmaz, proje sahibi iki ayrı yerden soru alır.
- **Worktree'nin repo içinde durması:** yol kısalır; ama ana klasördeki arama, biçim ve derleme araçları ikinci kopyayı da
  tarar ve klasör yok sayılmazsa commit'e girebilir.

## Revisit triggers
- İkiden çok paralel iş istenirse.
- Çakışma denetimi atlanır ve iki iş aynı dosyada ya da migration'da çakışırsa → kuralı bir betikle zorla.
- İkinci iş çoğu zaman çakışma yüzünden bekliyorsa.
