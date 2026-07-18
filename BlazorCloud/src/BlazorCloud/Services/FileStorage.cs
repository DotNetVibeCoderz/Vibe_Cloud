using Amazon.S3;
using Amazon.S3.Model;
using Azure.Storage.Blobs;

namespace BlazorCloud.Services;

public record StoredFile(string Name, string Url, string ContentType);

/// <summary>Physical file storage used for chat attachments & uploads. Provider chosen via Storage:Provider.</summary>
public interface IFileStorage
{
    Task<StoredFile> SaveAsync(Stream content, string fileName, string contentType);
}

public class FileSystemStorage(IWebHostEnvironment env) : IFileStorage
{
    public async Task<StoredFile> SaveAsync(Stream content, string fileName, string contentType)
    {
        var safe = $"{Guid.NewGuid().ToString()[..8]}-{Path.GetFileName(fileName)}";
        var dir = Path.Combine(env.WebRootPath, "uploads");
        Directory.CreateDirectory(dir);
        await using var fs = File.Create(Path.Combine(dir, safe));
        await content.CopyToAsync(fs);
        return new StoredFile(fileName, $"/uploads/{safe}", contentType);
    }
}

public class AzureBlobStorage(IConfiguration config) : IFileStorage
{
    public async Task<StoredFile> SaveAsync(Stream content, string fileName, string contentType)
    {
        var cs = config["Storage:AzureBlob:ConnectionString"]
                 ?? throw new InvalidOperationException("Storage:AzureBlob:ConnectionString belum dikonfigurasi.");
        var container = new BlobContainerClient(cs, config["Storage:AzureBlob:Container"] ?? "uploads");
        await container.CreateIfNotExistsAsync();
        var name = $"{Guid.NewGuid().ToString()[..8]}-{Path.GetFileName(fileName)}";
        var blob = container.GetBlobClient(name);
        await blob.UploadAsync(content, overwrite: true);
        return new StoredFile(fileName, blob.Uri.ToString(), contentType);
    }
}

/// <summary>Works for both AWS S3 and MinIO (MinIO = S3 API with a custom ServiceURL).</summary>
public class S3Storage(IConfiguration config) : IFileStorage
{
    public async Task<StoredFile> SaveAsync(Stream content, string fileName, string contentType)
    {
        var cfg = new AmazonS3Config { ForcePathStyle = true };
        var serviceUrl = config["Storage:S3:ServiceUrl"];
        if (!string.IsNullOrWhiteSpace(serviceUrl)) cfg.ServiceURL = serviceUrl; // MinIO / custom endpoint
        else cfg.AuthenticationRegion = config["Storage:S3:Region"] ?? "ap-southeast-1";

        using var client = new AmazonS3Client(
            config["Storage:S3:AccessKey"] ?? throw new InvalidOperationException("Storage:S3:AccessKey belum dikonfigurasi."),
            config["Storage:S3:SecretKey"], cfg);
        var bucket = config["Storage:S3:Bucket"] ?? "uploads";
        var key = $"{Guid.NewGuid().ToString()[..8]}-{Path.GetFileName(fileName)}";
        await client.PutObjectAsync(new PutObjectRequest { BucketName = bucket, Key = key, InputStream = content, ContentType = contentType });
        var baseUrl = string.IsNullOrWhiteSpace(serviceUrl) ? $"https://{bucket}.s3.amazonaws.com" : $"{serviceUrl.TrimEnd('/')}/{bucket}";
        return new StoredFile(fileName, $"{baseUrl}/{key}", contentType);
    }
}

public static class FileStorageSetup
{
    public static IServiceCollection AddFileStorage(this IServiceCollection services)
    {
        services.AddScoped<IFileStorage>(sp =>
        {
            var cfg = sp.GetRequiredService<IConfiguration>();
            return (cfg["Storage:Provider"] ?? "FileSystem").ToLowerInvariant() switch
            {
                "azureblob" => new AzureBlobStorage(cfg),
                "s3" or "minio" => new S3Storage(cfg),
                _ => new FileSystemStorage(sp.GetRequiredService<IWebHostEnvironment>()),
            };
        });
        return services;
    }
}
