# ubl-tr-efatura

C# (.NET 10) ile yazılmış GİB UBL-TR 1.2 uyumlu e-Fatura XML üretim, doğrulama, KDV/tevkifat hesaplama ve etkileşimli yerel web stüdyosu. Harici XML şema kütüphanesi olmadan doğrudan `System.Xml.Linq` kullanır.

![UBL-TR 1.2 e-Fatura Stüdyosu](docs/studio-efatura.png)

## Projeler

- `src/UblTr.Engine`: VKN/TCKN doğrulama, `decimal` kuruş hassasiyetli KDV ve tevkifat hesaplama, UBL-TR 1.2 XML yazıcı/okuyucu ve tutarlılık denetleyicisi.
- `src/UblTr.Studio`: Tarayıcıda açılan etkileşimli e-Fatura stüdyosu (`http://127.0.0.1:5142`). Hazır senaryolar, anlık VKN/TCKN kontrolü, canlı HTML fatura önizlemesi, `.xml` indirme ve XML doğrulayıcı içerir.
- `src/UblTr.Cli`: Komut satırından örnek fatura XML üretme, doğrulama ve HTML önizleme aracı.
- `tests/UblTr.Tests`: VKN/TCKN algoritma testleri, karma KDV + belge altı iskonto testleri, tevkifat, XML gidiş-dönüş ve web stüdyo HTTP testleri (`18` test).

## Çalıştırma ve testler

Tarayıcıda etkileşimli stüdyoyu açmak için `Start-Studio.bat` dosyasını veya şu komutu çalıştırın:

```powershell
dotnet run --project src/UblTr.Studio/UblTr.Studio.csproj -c Release
```

Tüm testleri çalıştırmak için:

```powershell
dotnet test UblTrEInvoice.sln -c Release
```

CLI örnek kullanım:

```powershell
dotnet run --project src/UblTr.Cli/UblTr.Cli.csproj -- sample ornek.xml
dotnet run --project src/UblTr.Cli/UblTr.Cli.csproj -- validate ornek.xml
dotnet run --project src/UblTr.Cli/UblTr.Cli.csproj -- preview ornek.xml ornek.html
```
