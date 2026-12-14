# Kod standartları

MatchForecast'teki `Coding standards.md` temel alındı; TR Market'e uyan kısımlar alındı, farklar belirtildi.
Yeni yazılan ve değiştirilen koda uygulanır. Dokunulmayan eski kod yalnızca bu kurallar için yeniden biçimlendirilmez.
Biçim kuralları kökteki `.editorconfig` dosyasındadır.

## Yorumlar ve dokümantasyon

**`<summary>`**
- Bir cümle hiçbir zaman iki satıra bölünmez; her tamamlanmış cümle kendi `///` satırındadır.
- `<summary>` ve `</summary>` her zaman kendi satırlarındadır; tek cümlelik açıklama üç satırdır.
- `<param>` / `<returns>` metotlarda yazılır ve silinmez; primary constructor parametreleri de sınıfın üstünde `<param>` ile açıklanır.
- Tasarım kararları (fail-open, sınır değerleri, maliyet koruması) `<remarks>` içinde madde madde yazılır.

**Dil:** Yorumlar, log mesajları ve exception metinleri İngilizce (ürün global satılıyor ve repo public olabilir; MatchForecast'te yorumlar Türkçe).
README ve bu dosya Türkçe.

**Soru işareti:** Yorumlarda ve arayüz metinlerinde soru işaretinden önce boşluk bırakılır ("is the database reachable ?").
Kod sözdizimi (`?.`, `??`, üçlü operatör, nullable tipler) hariç. Denetim: `python3 scripts/question-spacing.py` (düzeltmek için `--apply`).

## Biçim (C#)

- Dosya kapsamlı namespace, `System` using'leri önce ve alfabetik, gereksiz using bırakılmaz.
- Süslü parantez yeni satırda (Allman), girinti 4 boşluk (frontend ve yapılandırma 2).
- Private alan `_camelCase`, sabit ve `static readonly` `PascalCase`, async metot `...Async` (endpoint işleyicileri ve testler hariç).

## Backend

- **Saat:** `DateTime.Now` / `DateTimeOffset.UtcNow` yerine DI'daki `TimeProvider`.
- **İptal:** her async metot `CancellationToken` alır ve iletir. Yarıda kalmaması gereken kayıtta bilerek `CancellationToken.None` kullanılır ve nedeni yorumda yazılır.
- **Fail-open:** dış servis hatası (Qwen, KAP, TEFAS, SMTP) ana akışı durdurmaz; Warning loglanır.
  Desen: `catch (Exception ex) when (ex is not OperationCanceledException)`.
- **Loglama:** mesaj şablonu + parametre (`"Stored {Count} disclosures"`), string interpolation yok.
  Yeni gizli alan (şifre, token, anahtar) `LoggingMiddleware.SensitiveFields` listesine eklenir.
- **Ayarlar:** her grup bir `XxxOptions` sınıfı ve `Section` sabiti. Gizli değerler repoda ve `appsettings*.json`'da durmaz: geliştirmede user-secrets, canlıda sunucudaki `.env`.
- **Katmanlar:** Common (paket bağımlılığı yok) ← Data (yalnızca EF) ← Api / Worker. Loglama, hata yönetimi ve e-posta Logger'da.
- **Job'lar:** işlenen kayıt sayısını `context.Result`'a yazar; geçmiş ve hata e-postası `JobRunListener`'dan gelir.
- **Migration:** entity veya `MarketDbContext` değişince aynı commit'te migration oluşturulur; `MigrationTests` unutulanı yakalar.

## Testler

- Yeni davranış ve düzeltilen hata en az bir testle gelir.
- Ad: `Metot_Durum_Sonuç` (ör. `Token_WithWrongPassword_Returns401`).
- Dış servisler (Qwen, KAP, TEFAS) sahte `HttpMessageHandler` ile; testler internete ve Supabase'e çıkmaz.

## Frontend (Angular)

- Bileşenler standalone, durum `signal` ile; HTTP çağrıları yalnızca `core/api.ts` üzerinden.
- Access token yalnızca bellekte ve `sessionStorage`'da; `localStorage` kullanılmaz (sekme kapanınca oturum biter).
- Depolama erişimi `try/catch` içinde (gizli mod, kota).
- Erişilebilirlik: simge düğmelerde `aria-label`, form alanlarında `label`.
- Satır içi `<script>` ve olay özniteliği yok (CSP: `security-headers.conf`).

## Commit ve iş akışı

- Commit mesajı İngilizce, önekli: `feat:`, `fix:`, `refactor:`, `docs:`, `test:`, `chore:`.
- Push öncesi `scripts/check.sh` (`.githooks/pre-push`); bir kez etkinleştir: `git config core.hooksPath .githooks`.
- Pipeline kırmızıyken yeni iş birleştirilmez.
