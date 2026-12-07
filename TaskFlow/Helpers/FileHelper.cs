using Microsoft.AspNetCore.Http;

namespace TaskFlow.Helpers
{
    public static class FileHelper
    {
        /// <summary>
        /// Generates a unique file name while preserving the extension.
        /// </summary>
        public static string GenerateUniqueFileName(string originalFileName)
        {
            string extension = Path.GetExtension(originalFileName);

            return $"{Guid.NewGuid():N}{extension}";
        }

        /// <summary>
        /// Returns only the file name to prevent directory traversal.
        /// </summary>
        public static string GetSafeFileName(string fileName)
        {
            return Path.GetFileName(fileName);
        }

        /// <summary>
        /// Returns the file extension in lower case.
        /// </summary>
        public static string GetExtension(string fileName)
        {
            return Path.GetExtension(fileName).ToLowerInvariant();
        }

        /// <summary>
        /// Returns true if the file is an image.
        /// </summary>
        public static bool IsImage(string contentType)
        {
            return contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
        }

        // Logo uploads: the type comes from the file's first bytes, not its name or the browser's word. SVG is refused (it can carry script).
        public static string? ImageExtension(ReadOnlySpan<byte> head) =>
            head.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) ? ".png"
            : head.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }) ? ".jpg"
            : head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8) ? ".webp"
            : null;

        // Attachments that may open in the browser instead of downloading: real images and PDFs only, judged by their bytes.
        // Anything else (SVG, HTML, ...) could run script in our site, so it stays a download. Null = download it.
        public static string? PreviewContentType(ReadOnlySpan<byte> head) =>
            ImageExtension(head) is string ext ? ImageContentType(ext)
            : head.StartsWith("GIF8"u8) ? "image/gif"
            : head.StartsWith("%PDF-"u8) ? "application/pdf"
            : null;

        public static string ImageContentType(string extension) =>
            extension switch { ".png" => "image/png", ".jpg" => "image/jpeg", _ => "image/webp" };

        /// <summary>
        /// Converts bytes into a readable file size.
        /// </summary>
        public static string FormatFileSize(long bytes)
        {
            string[] sizes = { "B", "KB", "MB", "GB", "TB" };

            double length = bytes;
            int order = 0;

            while (length >= 1024 && order < sizes.Length - 1)
            {
                order++;
                length /= 1024;
            }

            return $"{length:0.##} {sizes[order]}";
        }

        /// <summary>
        /// Saves the uploaded file to disk.
        /// </summary>
        public static async Task SaveFileAsync(IFormFile file, string fullPath)
        {
            await using FileStream stream = new(fullPath, FileMode.Create);

            await file.CopyToAsync(stream);
        }

        /// <summary>
        /// Deletes a file if it exists.
        /// </summary>
        public static void DeleteFile(string fullPath)
        {
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }
        }
    }
}