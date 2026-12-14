# TR Market Events API

Türkiye sermaye piyasası bildirimlerini (KAP) ve fon verilerini (TEFAS) İngilizce, yapılandırılmış ve olay bazlı sunan REST API ve web arayüzü. .NET 10, ASP.NET Core Minimal API, EF Core 10 + PostgreSQL (Supabase), Quartz.NET, Qwen4, NLog, Angular 22.

> Backend yazıldığı ortamda derlenemedi (.NET SDK indirilemedi). İlk iş `dotnet build` ve `dotnet test` çalıştırıp çıkan hataları düzeltmek. Angular arayüzü derlendi ve sahte bir API ile tarayıcıda denendi.

## Yapı

```
TrMarket.slnx
Directory.Build.props        net10.0, nullable, XML doc
Directory.Packages.props     merkezi paket sürümleri
docker-compose.yml           yerel PostgreSQL 17 (isteğe bağlı)
docker-compose.prod.yml      canlı: api + worker + web (nginx + Angular) + cloudflared
azure-pipelines.yml          Test (backend testleri + Angular derleme) -> Deploy (aynı VPS agent'ı)
Coding standards.md          MatchForecast'ten uyarlanan kod standartları
.editorconfig                biçim kuralları (MatchForecast ile aynı)
.githooks/pre-push           push öncesi scripts/check.sh
scripts/check.sh             pipeline'daki kontrollerin hepsi, yerelde
scripts/question-spacing.py  soru işaretinden önce boşluk kuralı (MatchForecast'teki betik)
sql/001_supabase_setup.sql   trmarket_app rolü + trmarket şeması
src/
  TrMarket.Common/           enum'lar, olay alanı record'ları, DTO'lar, plan kuralları (paket bağımlılığı yok)
  TrMarket.Data/             entity'ler, MarketDbContext, migration'lar, açılışta migration (MarketDbMigrations), seed
  TrMarket.Logger/           NLog, istek loglama + gizli alan maskeleme, exception middleware, hata e-postası
  TrMarket.Api/              Minimal API, JWT + API key, Scalar, rate limit, kota, sağlık kontrolleri (+ Dockerfile)
  TrMarket.Worker/           Quartz job'ları: KAP, TEFAS, Qwen4 zenginleştirme, webhook, job geçmişi (+ Dockerfile)
frontend/                    Angular 22 arayüzü: giriş, olaylar, fonlar, hesap / API key, admin job geçmişi (+ Dockerfile, nginx)
tests/
  TrMarket.Tests/            xUnit: eksik migration, entegrasyon (auth, API key, plan, kota), birim testleri
```

Referanslar: `Api → Data → Common`, `Worker → Data → Common`; Api ve Worker ayrıca `→ Logger`.

## Tasarım kararları ve gerekçeleri

| Karar | Neden |
| --- | --- |
| Common + Data + Api + Worker | Entity, DbContext ve migration'lar tek Data projesinde; API ve Worker aynı modeli kullanır. Enum ve DTO'lar Common'da, böylece EF Core'a bağımlı olmadan paylaşılır. |
| API ve Worker ayrı süreç | LLM çağrıları ve TEFAS taraması uzun sürer; API'nin yanıt süresini etkilememeli. |
| Kullanıcı adı/şifre → JWT | Müşteri `POST /v1/auth/token` ile 60 dakikalık token alır. Plan token içinde taşındığı için her istekte kimlik için veritabanına gidilmez. Bedeli: plan değişikliği veya hesap kapatma, mevcut token bitince etkili olur. |
| JWT veya API key, ikisinden biri yeter | İnsanlar ve Scalar şifreyle giriş yapıp JWT kullanır; sunucular ve script'ler süresi dolmayan `X-Api-Key` kullanır. `X-Api-Key` başlığı varsa API key şeması, yoksa JWT şeması devreye girer. İkisi de aynı claim'leri (client_id, plan, role) üretir, endpoint'ler farkı görmez. |
| API key SHA-256 ile, şifre PBKDF2 ile | API key 192 bit rastgele olduğu için hızlı hash yeterli; şifre insan seçimi olabileceği için yavaş hash gerekir. Her müşterinin tek anahtarı var; yenisi eskisini anında geçersiz kılar. |
| Şifreler PasswordHasher ile | ASP.NET Core Identity'nin PBKDF2 hasher'ı; Identity'nin tamamını (tablolar, UI) getirmeden yalnızca hash kısmı. |
| Login için IP başına 10/dk | Şifre denemesini yavaşlatır. |
| Scalar | `/scalar` adresinde etkileşimli dokümantasyon; Bearer alanı OpenAPI dokümanındaki güvenlik şemasından gelir. |
| Qwen4-Max, thinking kapalı | Model varsayılan olarak düşünme moduyla çalışır ve düşünme token'ları çıktı olarak faturalanır; çeviri ve alan çıkarımı için gerekmiyor. OpenAI uyumlu API kullanıldığı için `BaseUrl` ve `Model` değiştirilerek açık ağırlıklı bir Qwen4 modeline (Ollama, vLLM) geçilebilir. |
| Her bildirim bir kez zenginleştirilir | LLM maliyeti müşteri sayısıyla değil bildirim sayısıyla büyür. |
| Enum'lar veritabanında isim olarak | MatchForecast ile aynı kural; aynı veritabanında tutarlılık ve okunabilir veri. |
| Supabase, MatchForecast projesinde ayrı şema | Ek maliyet yok; ayrı rol sayesinde iki uygulama birbirinin tablolarına erişemez. Migration geçmişi de `trmarket` şemasında. |
| Redis yok (v1) | Tek API örneğinde PostgreSQL yeterli. Birden fazla API örneğine geçince rate limit Redis'e taşınır. |
| Kota PostgreSQL'de günlük satırla | Günlük satır hem Free'nin günlük hem ücretli planların aylık kotasını karşılar. |
| Keyset cursor | Olay akışı büyüdükçe `OFFSET` yavaşlar; `(PublishedAt, KapDisclosureId)` indeksiyle sabit hızda kalır. |
| Gecikme planda | Free 24 saat, Developer 15 dk; aynı kural webhook teslim zamanına da uygulanır. |
| Logger projesi (MatchForecast'teki gibi) | NLog ile günlük dosyalar (`logs/trmarket.api-<tarih>.log`, Worker ayrı dosyada), istek ve yanıt gövdeleri `password`, `accessToken`, `apiKey`, `secret` maskelenerek ve 4.000 karakterle kesilerek loglanır. Header'lar loglanmaz. 5xx hatalar ve hata veren job'lar admine e-postayla bildirilir (aynı hata 30 dk'da bir). |
| SMTP Logger'da | MatchForecast'te SMTP ayrı Infrastructure projesinde; burada öyle bir proje yok ve hem API hem Worker e-posta gönderiyor. İki sınıf için yeni proje açılmadı. |
| `CF-Connecting-IP` | Cloudflare → cloudflared → nginx → API zincirinde bağlantı adresi herkes için aynı. `Network:TrustCloudflareHeader` açıkken (yalnızca canlıda, compose'da) rate limit gerçek IP'ye göre çalışır. |
| `/healthz` ve `/healthz/ready` | Docker healthcheck liveness'a bakar (veritabanı kesintisi container'ı yeniden başlatmasın); `/ready` veritabanına bağlanır, dış izleme için. Supabase projesi duraklatılınca da burada görünür. |
| Job geçmişi tek listener'dan | Her job işlediği kayıt sayısını `context.Result`'a yazar; `JobRunListener` başarılı ve kayıt işleyen ya da hata veren çalışmaları `JobRuns` tablosuna yazar, hatada e-posta gönderir. Boş çalışmalar yazılmaz (15 saniyelik webhook job'ı günde binlerce boş satır üretirdi); 30 günden eski satırlar her gece silinir. |
| Angular arayüzü basit tutuldu | Giriş, olay akışı (filtre + sayfalama), fonlar ve fon detayı, hesap (kullanım, API key), admin için job geçmişi. Token yalnızca `sessionStorage`'da; sekme kapanınca oturum biter. Arayüz İngilizce, çünkü müşteri kitlesi yabancı. |
| KAP ve TEFAS istemcileri boş | KAP Veri Yayın Servisi dokümanı MKK sözleşmesiyle, TEFAS kullanımı Takasbank onayıyla gelir. Job'lar `Sources:*:Enabled` false iken zamanlanmaz. |

## Kurulum

### 1. Veritabanı (Supabase, MatchForecast projesi)

1. MatchForecast projesinin SQL editöründe `sql/001_supabase_setup.sql` dosyasını çalıştır (şifreyi değiştir).
2. Dashboard > Connect > **Session pooler** bilgisini al. Kullanıcı adı `trmarket_app.<PROJECT-REF>` biçiminde.
3. Supabase Data API ayarlarında `trmarket` şemasını "exposed schemas" listesine **ekleme**.

Transaction pooler (6543) kullanılacaksa bağlantı cümlesine `Max Auto Prepare=0;No Reset On Close=true` eklenmeli. Ücretsiz planda 500 MB proje başına ve MatchForecast ile paylaşılıyor; ilk ücretli müşteride `pg_dump --schema=trmarket` ile ayrı projeye taşı.

### 2. Gizli bilgiler (user-secrets)

```bash
# API
dotnet user-secrets set "ConnectionStrings:Market" "Host=...;Port=5432;Database=postgres;Username=trmarket_app.<PROJECT-REF>;Password=...;SSL Mode=Require;Maximum Pool Size=10" --project src/TrMarket.Api
dotnet user-secrets set "Jwt:SigningKey" "$(openssl rand -base64 48)" --project src/TrMarket.Api

# Worker
dotnet user-secrets set "ConnectionStrings:Market" "...;Maximum Pool Size=5" --project src/TrMarket.Worker
dotnet user-secrets set "Qwen:ApiKey" "<Model Studio API key>" --project src/TrMarket.Worker
```

Qwen `BaseUrl` varsayılanı Model Studio Singapur (uluslararası) OpenAI uyumlu adresi. Model Studio konsolunda API key'in oluşturulduğu bölgenin adresini kontrol et; Frankfurt gibi başka bir bölgede adres farklı olabilir.

### 3. Migration

Migration'lar **API açılırken otomatik uygulanır** (`MarketDbMigrations.ApplyAsync`, MatchForecast'teki gibi). `dotnet ef database update` gerekmez. Worker migration uygulamaz; API'nin uygulamasını bekler, sonra job'larını başlatır. `dotnet ef` komutları Program.cs'i çalıştırdığında bu adım `EF.IsDesignTime` ile atlanır.

Yalnızca migration **oluşturmak** elle yapılır:

```bash
dotnet tool install --global dotnet-ef
dotnet ef migrations add Initial -p src/TrMarket.Data -s src/TrMarket.Api -o Migrations
```

Entity veya `MarketDbContext` değişip migration oluşturulmazsa EF Core 9+ açılışta hata verir ve API başlamaz. Bu bilerek böyle: eksik migration canlıya sessizce gitmez.

### 4. Yerelde çalıştırma

```bash
dotnet run --project src/TrMarket.Api      # http://localhost:5080, migration'ları uygular; Scalar: /scalar
dotnet run --project src/TrMarket.Worker
cd frontend && npm install && npm start    # http://localhost:4200, /v1 isteklerini 5080'e yönlendirir (proxy.conf.json)

# Müşteri oluştur (migration'lar önce uygulanır); üretilen şifre bir kez ekrana yazılır
dotnet run --project src/TrMarket.Api -- create-client test-client pro
```

Loglar: `src/TrMarket.Api/bin/Debug/net10.0/logs/` ve Worker'ın aynı klasörü; Docker'da `./logs/api` ve `./logs/worker`.

### 5. Docker ile canlı ortam

`docker-compose.prod.yml` dört container çalıştırır: `api`, `worker`, `web` (nginx: Angular arayüzü, `/v1`, `/healthz`, `/scalar`, `/openapi` isteklerini API'ye iletir) ve kendi Cloudflare Tunnel'ı (`cloudflared`). Dışarıya port açılmaz; erişim yalnızca tunnel üzerinden. `name: trmarket` sayesinde aynı sunucudaki MatchForecast container ve ağlarıyla karışmaz.

Sunucuda repo kökünde bir `.env` dosyası (repoya girmez):

```
MARKET_DB=Host=<POOLER-HOST>.pooler.supabase.com;Port=5432;Database=postgres;Username=trmarket_app.<PROJECT-REF>;Password=...;SSL Mode=Require
JWT_SIGNING_KEY=<openssl rand -base64 48>
QWEN_API_KEY=<Model Studio API key>
TRMARKET_TUNNEL_TOKEN=<Cloudflare Tunnel token>

# İsteğe bağlı: hata e-postaları (MatchForecast'in Gmail uygulama şifresi kullanılabilir)
SMTP_ENABLED=true
SMTP_USERNAME=<gmail adresi>
SMTP_PASSWORD=<Gmail uygulama şifresi>
SMTP_ADMIN_EMAIL=<hataların gideceği adres>
```

```bash
docker compose -f docker-compose.prod.yml up -d --build
docker compose -f docker-compose.prod.yml logs -f api   # "Applying N migration(s)" satırlarını gör
```

Sıra: API açılır, migration'ları uygular, `/healthz` sağlıklı olunca Worker başlar. Eksik bir değişken varsa compose hiç başlamaz ve hangisinin eksik olduğunu yazar. Cloudflare panelinde public hostname: `<domain>` → `http://web:80`.

**Pipeline:** `azure-pipelines.yml` MatchForecast'in VPS agent'ını (`matchforecast-vps` havuzu) kullanır. Sunucuda bir kez: `git clone <repo> /opt/trmarket`, `.env` dosyasını oluştur, Azure DevOps'ta yeni pipeline'ı bu dosyadan tanımla. Sonrasında `main`'e her push: testler → Angular derleme → `git pull` + `docker compose up -d --build`.

**Push öncesi kontrol:** `git config core.hooksPath .githooks` (bir kez). Her push'tan önce `scripts/check.sh` çalışır: soru işareti boşluk kuralı, Angular derleme, `dotnet test`.

`MARKET_DB` sonuna `;` koyma; compose havuz boyutunu (API 10, Worker 5) arkasına ekler. Şifrede `$` varsa `.env` içinde `$$` yaz (compose `$`'ı değişken sanar).

### Test hesapları

`Initial` migration'ı iki hesabı da veritabanına yazar (`SeedClients`, `HasData`):

| Kullanıcı | Rol | Plan | Amaç |
| --- | --- | --- | --- |
| `admin` | Admin | Business | Gecikmesiz veri, takvim, metrikler, admin politikası |
| `testuser` | User | Developer | 15 dk gecikme, aylık kota, 1 webhook |

Şifreler repoda yok; yalnızca PBKDF2 hash'leri var. Bu hesaplar Supabase'deki gerçek veritabanına da yazılır: canlıya çıkmadan önce şifrelerini değiştir ya da bir migration ile sil.

## Testler

```bash
dotnet test tests/TrMarket.Tests/TrMarket.Tests.csproj -c Release
```

MatchForecast'teki yapıyla aynı: entegrasyon testleri `WebApplicationFactory<Program>` ile API'yi "Testing" ortamında açar; Npgsql yerine bellek içi veritabanı, kota sayacı yerine bellek içi sayaç, sabit bir JWT anahtarı kullanır. Supabase'e, user-secrets'a ve Qwen'e bağlanmaz.

| Dosya | Ne kontrol eder |
| --- | --- |
| `MigrationTests` | Entity veya DbContext değişip migration oluşturulmadıysa kırmızı olur (açılışta API'nin hata vermesinden önce) |
| `AuthIntegrationTests` | Login, yanlış şifre, kapalı hesap, JWT, API key oluşturma, yenilenen anahtarın eskisinin reddi |
| `PlanIntegrationTests` | Free 24 saat gecikme, Pending olayların gizlenmesi, takvim ve webhook plan kısıtları, günlük kota (429), kullanım sayacı |
| `ContractTests` | Cursor formatı, olay tipi adları, olay JSON'unda `kind` ayırıcısı ve Türkçe başlığa düşüş |
| `FundMathTests` | Getiri, maksimum düşüş, volatilite |
| `QwenEnricherTests` | Qwen isteğinin biçimi (model, JSON modu, thinking kapalı) ve model çıktısının tipli alanlara eşlenmesi |
| `SeedClientsTests` | Elle yazılmış seed hash'lerinin Identity V3 formatında olması |
| `OperationsIntegrationTests` | `/healthz` ve `/healthz/ready`, `/v1/me`, admin job geçmişinin yalnızca Admin'e açık olması ve sıralaması |
| `LoggingAndNetworkTests` | Log maskeleme (iç içe alanlar dahil) ve kesme, `CF-Connecting-IP`'nin yalnızca güvenilirken okunması |

`MigrationTests`, ilk `Initial` migration'ı oluşturulana kadar kırmızıdır; bu beklenen durum.

Bellek içi veritabanı ham SQL ve `ExecuteDeleteAsync` çalıştıramaz. Bu yüzden kota sayacı `IUsageStore` arkasında ve webhook silme gibi `ExecuteDeleteAsync` kullanan uçlar entegrasyon testlerinde yok.

## Kullanım

```bash
# 1. Token al
curl -X POST https://localhost:5001/v1/auth/token \
  -H "Content-Type: application/json" \
  -d '{"username":"test-client","password":"<şifre>"}'
# -> {"accessToken":"eyJ...","tokenType":"Bearer","expiresIn":3600}

# 2. İstek at
curl https://localhost:5001/v1/events?type=dividend \
  -H "Authorization: Bearer eyJ..."
```

```bash
# 3. (İsteğe bağlı) Sunucudan sunucuya kullanım için API key oluştur; JWT ile çağrılır, anahtar bir kez gösterilir
curl -X POST https://localhost:5001/v1/account/api-key -H "Authorization: Bearer eyJ..."
# -> {"apiKey":"trm_...","header":"X-Api-Key","note":"..."}

# 4. Artık token gerekmez
curl https://localhost:5001/v1/events?type=dividend -H "X-Api-Key: trm_..."

# Anahtarı iptal et
curl -X DELETE https://localhost:5001/v1/account/api-key -H "X-Api-Key: trm_..."
```

Scalar'da: önce `POST /v1/auth/token` çalıştır, dönen `accessToken` değerini Bearer alanına yapıştır; ya da API key alanına `trm_...` anahtarını gir.

## Endpoint'ler

| Metot | Yol | Plan |
| --- | --- | --- |
| POST | `/v1/auth/token` | Anonim |
| GET | `/v1/companies?index=XU100` | Tümü |
| GET | `/v1/companies/{ticker}` | Tümü |
| GET | `/v1/events?ticker=&type=dividend&from=&to=&index=&cursor=&limit=` | Tümü (gecikme plana göre) |
| GET | `/v1/events/{id}` | Tümü |
| GET | `/v1/calendar/dividends?from=&days=90` | Pro, Business |
| GET | `/v1/funds?type=&manager=&currency=` | Tümü |
| GET | `/v1/funds/{code}` | Tümü |
| GET | `/v1/funds/{code}/prices?from=&to=` | Free son 1 yıl, diğerleri tam arşiv |
| GET | `/v1/funds/{code}/metrics` | Pro, Business |
| POST | `/v1/webhooks` | Developer (1), Pro (10), Business (100) |
| DELETE | `/v1/webhooks/{id}` | Webhook sahibi |
| GET | `/v1/usage` | Tümü |
| POST | `/v1/account/api-key` | Tümü (oluşturur veya yeniler) |
| DELETE | `/v1/account/api-key` | Tümü |
| GET | `/v1/me` | Tümü (kullanıcı adı, plan, rol, API key var mı) |
| GET | `/v1/admin/job-runs?job=&limit=` | Yalnızca Admin |
| GET | `/healthz`, `/healthz/ready` | Anonim |

## Webhook imzası

Her istekte `X-TrMarket-Timestamp` ve `X-TrMarket-Signature: sha256=<hex>` gelir. İmza `HMACSHA256(secret, timestamp + "." + body)`.

```csharp
var expected = Convert.ToHexStringLower(HMACSHA256.HashData(
    Encoding.UTF8.GetBytes(secret),
    Encoding.UTF8.GetBytes($"{timestamp}.{body}")));
var valid = CryptographicOperations.FixedTimeEquals(
    Encoding.ASCII.GetBytes(expected),
    Encoding.ASCII.GetBytes(signatureHeader["sha256=".Length..]));
```

Timestamp 5 dakikadan eskiyse istek reddedilmeli.

## Qwen4 maliyet tahmini

Qwen4-Max fiyatı (Singapur): milyon input token başına 1,5 USD, milyon output token başına 4,5 USD. Bildirim başına yaklaşık 3.000 input ve 400 output token varsayımıyla 1.000 bildirim ≈ 4,5 + 1,8 = **6,3 USD**. Gerçek token sayısını ilk hafta loglardan ölç.

## Açık işler

- [ ] `dotnet build`, `dotnet test` ve ilk migration; `WebhookSubscriptions.Types` dizisinin `text[]` olarak eşlendiğini ve bellek içi veritabanında da çalıştığını kontrol et
- [ ] Quartz 3.15.0 sürümünü doğrula (diğer paketler MatchForecast'teki sürümlere hizalı)
- [ ] Docker imajlarını sunucuda bir kez derle; bellek: MatchForecast ile aynı 2 GB sunucuda `docker stats`
- [ ] MKK'dan KAP lisans yanıtı, ardından `KapClient`
- [ ] Takasbank onayı, ardından `TefasClient`
- [ ] Webhook URL'lerinde SSRF koruması: özel IP aralıklarını çözümleme sonrası engelle
- [ ] Şifre değiştirme ve müşteri kapatma endpoint'leri (şimdilik yalnızca `create-client` komutu var); bunlar `Admin` politikasıyla korunacak ilk admin endpoint'leri olur
- [ ] Canlıya çıkmadan önce seed hesaplarının şifrelerini değiştir veya hesapları kaldır
- [ ] 50 gerçek bildirimle Qwen4 çıktısının doğruluğunu elle ölç
- [ ] `JobRunListener` için birim testi (Quartz bağlamı sahte nesneyle)
- [ ] Önceki gözden geçirmeden kalanlar: LLM kesintisinde `Failed` olayların yeniden denenmesi, `BodyTr` saklama süresi
- [ ] v2: EVDS kurlarıyla USD getirisi ve Sharpe oranı
