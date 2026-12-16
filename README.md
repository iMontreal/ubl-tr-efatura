# ubl-tr-efatura

C# (.NET 10) ile yazılmış GİB UBL-TR 1.2 uyumlu e-Fatura XML üretim, doğrulama, KDV/tevkifat hesaplama ve HTML önizleme kütüphanesi. Harici XML şema kütüphanesi olmadan doğrudan `System.Xml.Linq` kullanır.

## Projeler

- `src/UblTr.Engine`: VKN/TCKN doğrulama, `decimal` kuruş hassasiyetli KDV ve tevkifat hesaplama, UBL-TR 1.2 XML yazıcı/okuyucu ve tutarlılık denetleyicisi.
- `src/UblTr.Cli`: Örnek fatura XML üretme, mevcut XML doğrulama ve tarayıcıda açılabilir HTML fatura görüntüsü üretme komutu.
- `tests/UblTr.Tests`: VKN/TCKN algoritma testleri, karma KDV + belge altı iskonto testleri, tevkifat ve XML gidiş-dönüş doğrulama testleri.

## Neler var?

- 10 haneli VKN ve 11 haneli TCKN kontrol basamağı sağlamaları.
- Kalem iskontosu ve belge geneli iskontosunu kuruş artığı kalmayacak şekilde satırlara yayan matrah hesabı.
- Karma KDV oranları (`0`, `1`, `10`, `20`), `ISTISNA` muafiyet kodu kontrolü ve `TEVKIFAT` kesinti hesabı.
- Tutarlılık kontrolleri: `LineExtensionAmount`, `TaxExclusiveAmount`, `TaxInclusiveAmount`, `WithholdingTaxTotal` ve `PayableAmount` eşitlikleri.
- Not: Resmi GİB XSLT/Schematron paketlerini gömülü olarak içermez; yapısal UBL-TR 1.2 elemanları ve mali alan kurallarını kontrol eder.

## Çalıştırma ve testler

```powershell
dotnet test UblTrEInvoice.sln -c Release
```

CLI örnek kullanım:

```powershell
dotnet run --project src/UblTr.Cli/UblTr.Cli.csproj -- sample ornek.xml
dotnet run --project src/UblTr.Cli/UblTr.Cli.csproj -- validate ornek.xml
dotnet run --project src/UblTr.Cli/UblTr.Cli.csproj -- preview ornek.xml ornek.html
```
