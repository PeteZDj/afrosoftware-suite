using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace AfroSoftware.Desktop;

public sealed record Product(string Id, string Name, string Version, string Url, string Sha256, long Bytes, string Executable, string Description);
public static class ReleaseChannel
{
    const string Feed = "https://afrosoftware.com/downloads/suite/catalog.json";
    static readonly HttpClient Client = new() {Timeout = TimeSpan.FromMinutes(15)};
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static async Task<Product[]> Read(CancellationToken token)
    {
        var envelope = JsonDocument.Parse(await Client.GetByteArrayAsync(Feed,token)).RootElement;
        var payload = envelope.GetProperty("payload").GetBytesFromBase64();
        using var rsa = RSA.Create();
        using var key = typeof(ReleaseChannel).Assembly.GetManifestResourceStream("release-public.pem") ?? throw new InvalidDataException("Missing release key");
        using var reader = new StreamReader(key);
        rsa.ImportFromPem(reader.ReadToEnd());
        if (!rsa.VerifyData(payload,envelope.GetProperty("signature").GetBytesFromBase64(),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))
            throw new InvalidDataException("The update catalog signature did not match.");
        return JsonSerializer.Deserialize<Product[]>(payload,Json) ?? throw new InvalidDataException("Invalid catalog");
    }
    public static async Task<string> Download(Product item, IProgress<int>? progress, CancellationToken token)
    {
        if (!Uri.TryCreate(item.Url,UriKind.Absolute,out var url) || url.Scheme!="https" || item.Bytes<1 || item.Bytes>4_000_000_000 || !Version.TryParse(item.Version,out _))
            throw new InvalidDataException("Invalid installer details");
        var cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AfroSoftware","Installers");
        Directory.CreateDirectory(cache);
        var file=Path.Combine(cache,item.Id+"-"+item.Version+".exe");
        async Task<bool> Matches(string path) {
            if(!File.Exists(path) || new FileInfo(path).Length!=item.Bytes)return false;
            using var stream=File.OpenRead(path);
            return Convert.ToHexString(await SHA256.HashDataAsync(stream,token)).Equals(item.Sha256,StringComparison.OrdinalIgnoreCase);
        }
        if(await Matches(file))return file;
        var tmp=file+"."+Guid.NewGuid()+".part";
        try{
            using var response=await Client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token);
            response.EnsureSuccessStatusCode();
            using var input=await response.Content.ReadAsStreamAsync(token);
            await using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                var buffer=new byte[131072]; long total=0; int count;
                while((count=await input.ReadAsync(buffer,token))!=0){
                    total+=count;
                    if(total>item.Bytes)throw new InvalidDataException("Download exceeded the published size");
                    await output.WriteAsync(buffer.AsMemory(0,count),token);
                    progress?.Report((int)(total*100/item.Bytes));
                }
            }
            if(!await Matches(tmp))throw new InvalidDataException("The installer did not match the published checksum");
            File.Move(tmp,file,true); return file;
        }finally{File.Delete(tmp);}
    }
    public static Process? Install(string path) => Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
    public static async Task<bool> CheckSelf(Form owner,string id,Version running,bool manual,CancellationToken token,Product[]? catalog=null)
    {
        try {
            var product=(catalog??await Read(token)).Single(p=>p.Id==id);
            if(Version.Parse(product.Version)<=new Version(running.Major,running.Minor,Math.Max(0,running.Build))){
                if(manual)MessageBox.Show(owner,"You're up to date.",product.Name); return false;
            }
            var path=await Download(product,null,token);
            if(owner.IsDisposed || token.IsCancellationRequested)return false;
            if(MessageBox.Show(owner,$"{product.Name} {product.Version} is ready. Close the app and install it now?",product.Name,MessageBoxButtons.YesNo,MessageBoxIcon.Information)!=DialogResult.Yes)return false;
            return Install(path)!=null;
        }catch(OperationCanceledException){return false;}
        catch(Exception ex){if(manual && !owner.IsDisposed)MessageBox.Show(owner,ex.Message,"Updates");return false;}
    }
}

