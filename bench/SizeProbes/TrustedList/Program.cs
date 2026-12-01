using System.Security.Cryptography.X509Certificates;
using Broadside.Signatures;

// Verify and read one trusted list offline (issue #677): tsl-be.xml is signed by the certificate in tsl-be-signer.pem. This probe also
// proves that SignedXml's RSA path survives Native AOT trimming.
using X509Certificate2 signer = X509Certificate2.CreateFromPem(File.ReadAllText(args[1]));
using FileStream tsl = File.OpenRead(args[0]);
PdfTrustedList list = PdfTrustedLists.OpenSigned(tsl, [signer]);
Console.WriteLine($"trusted list {list.TerritoryCode}: {list.Services.Count} services");
return list.Services.Count == 1 && list.Problems.Count == 0 ? 0 : 1;
