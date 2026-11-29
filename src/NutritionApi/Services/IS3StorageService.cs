using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;
using NutritionApi.Configuration;

namespace NutritionApi.Services;

public record PresignedUpload(string Url, string S3Key, DateTime ExpiresAt, Dictionary<string, string> Headers);

public interface IS3StorageService
{
    Task<PresignedUpload> CreatePresignedPutAsync(string key, string contentType, long maxBytes, TimeSpan ttl, CancellationToken ct = default);
    Task<string> CreatePresignedGetAsync(string key, TimeSpan ttl, CancellationToken ct = default);
    Task PutObjectAsync(string key, Stream data, string contentType, CancellationToken ct = default);
    Task DeleteObjectAsync(string key, CancellationToken ct = default);
    Task DeletePrefixAsync(string prefix, CancellationToken ct = default);
    string PublicUrl(string key);
}

public class S3StorageService : IS3StorageService
{
    private readonly AmazonS3Client _s3;
    private readonly S3Options _opt;

    public S3StorageService(IOptions<AppOptions> options)
    {
        _opt = options.Value.S3;
        var cfg = new AmazonS3Config { RegionEndpoint = Amazon.RegionEndpoint.GetBySystemName(_opt.Region) };
        if (!string.IsNullOrEmpty(_opt.Endpoint))
        {
            cfg.ServiceURL = _opt.Endpoint;
            cfg.ForcePathStyle = true;
        }
        _s3 = new AmazonS3Client(_opt.AccessKey, _opt.SecretKey, cfg);
    }

    public Task<PresignedUpload> CreatePresignedPutAsync(string key, string contentType, long maxBytes, TimeSpan ttl, CancellationToken ct = default)
    {
        var req = new GetPreSignedUrlRequest
        {
            BucketName = _opt.Bucket,
            Key = key,
            Verb = HttpVerb.PUT,
            Expires = DateTime.UtcNow.Add(ttl),
            ContentType = contentType,
        };
        req.Parameters["Content-Length"] = maxBytes.ToString(); // not enforced by MinIO presign; enforced at upload proxy
        var url = _s3.GetPreSignedURL(req);
        return Task.FromResult(new PresignedUpload(url, key, req.Expires ?? DateTime.UtcNow.Add(ttl), new Dictionary<string, string> { ["Content-Type"] = contentType }));
    }

    public Task<string> CreatePresignedGetAsync(string key, TimeSpan ttl, CancellationToken ct = default)
    {
        var req = new GetPreSignedUrlRequest
        {
            BucketName = _opt.Bucket,
            Key = key,
            Verb = HttpVerb.GET,
            Expires = DateTime.UtcNow.Add(ttl),
        };
        return Task.FromResult(_s3.GetPreSignedURL(req));
    }

    public async Task PutObjectAsync(string key, Stream data, string contentType, CancellationToken ct = default)
    {
        await _s3.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _opt.Bucket,
            Key = key,
            InputStream = data,
            ContentType = contentType,
            AutoCloseStream = true,
        }, ct);
    }

    public async Task DeleteObjectAsync(string key, CancellationToken ct = default) =>
        await _s3.DeleteObjectAsync(_opt.Bucket, key, ct);

    public async Task DeletePrefixAsync(string prefix, CancellationToken ct = default)
    {
        ListObjectsV2Response? list;
        string? token = null;
        do
        {
            list = await _s3.ListObjectsV2Async(new ListObjectsV2Request { BucketName = _opt.Bucket, Prefix = prefix, ContinuationToken = token }, ct);
            foreach (var obj in list.S3Objects)
                await _s3.DeleteObjectAsync(_opt.Bucket, obj.Key, ct);
            token = list.IsTruncated == true ? list.NextContinuationToken : null;
        } while (token != null);
    }

    public string PublicUrl(string key) =>
        string.IsNullOrEmpty(_opt.PublicBaseUrl) ? key : $"{_opt.PublicBaseUrl.TrimEnd('/')}/{key}";
}

/// <summary>Fake in-memory storage for tests / offline dev. Returns deterministic URLs.</summary>
public class FakeS3StorageService : IS3StorageService
{
    private readonly S3Options _opt;
    public FakeS3StorageService(IOptions<AppOptions> options) => _opt = options.Value.S3;

    public Task<PresignedUpload> CreatePresignedPutAsync(string key, string contentType, long maxBytes, TimeSpan ttl, CancellationToken ct = default) =>
        Task.FromResult(new PresignedUpload($"https://fake-s3.local/{_opt.Bucket}/{key}?presigned=1", key, DateTime.UtcNow.Add(ttl),
            new Dictionary<string, string> { ["Content-Type"] = contentType }));

    public Task<string> CreatePresignedGetAsync(string key, TimeSpan ttl, CancellationToken ct = default) =>
        Task.FromResult($"https://fake-s3.local/{_opt.Bucket}/{key}?get=1");

    public Task PutObjectAsync(string key, Stream data, string contentType, CancellationToken ct = default) => Task.CompletedTask;
    public Task DeleteObjectAsync(string key, CancellationToken ct = default) => Task.CompletedTask;
    public Task DeletePrefixAsync(string prefix, CancellationToken ct = default) => Task.CompletedTask;
    public string PublicUrl(string key) => $"https://fake-s3.local/{_opt.Bucket}/{key}";
}
