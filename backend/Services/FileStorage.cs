using BatamSg.Api.Options;
using Microsoft.Extensions.Options;

namespace BatamSg.Api.Services;

public sealed record StoredFile(string RelativePath, string FileName);

public interface IFileStorage
{
    Task<StoredFile> SaveAsync(string batchId, string fileName, byte[] content, CancellationToken cancellationToken);
}

public sealed class LocalFileStorage : IFileStorage
{
    private readonly string _contentRoot;
    private readonly string _root;

    public LocalFileStorage(IWebHostEnvironment environment, IOptions<StorageOptions> options)
    {
        _contentRoot = environment.ContentRootPath;
        _root = Path.Combine(_contentRoot, options.Value.RootPath);
        Directory.CreateDirectory(_root);
    }

    public async Task<StoredFile> SaveAsync(
        string batchId,
        string fileName,
        byte[] content,
        CancellationToken cancellationToken)
    {
        var safeBatch = new string(batchId
            .Replace("0x", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Where(char.IsLetterOrDigit)
            .ToArray());
        var safeName = string.IsNullOrWhiteSpace(fileName) ? "certificate.bin" : Path.GetFileName(fileName);

        var directory = Path.Combine(_root, "batches", safeBatch);
        Directory.CreateDirectory(directory);

        var fullPath = Path.Combine(directory, safeName);
        await File.WriteAllBytesAsync(fullPath, content, cancellationToken);
        var relative = Path.GetRelativePath(_contentRoot, fullPath);

        return new StoredFile(relative, safeName);
    }
}
