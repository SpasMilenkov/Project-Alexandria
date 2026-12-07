namespace Alexandria.Data.Models;

public static class ValidationConstants
{
    public static class StringLengths
    {
        public const int ShortString = 50;
        public const int MediumString = 255;
        public const int LongString = 1000;
        public const int ExtraLongString = 2000;
        public const int UserId = 450; // ASP.NET Identity standard
        public const int IpAddress = 45; // longest textual IPv6 form
    }

    public static class FileConstants
    {
        public const long MinFileSize = 0;
        public const long MaxFileSize = long.MaxValue;
    }

    // Argon2id bounds for client-side encryption. The floor is OWASP's minimum (19 MiB, 2 passes),
    // which the light preset uses; the ceiling keeps a file openable on a phone.
    public static class EncryptionConstants
    {
        public const int MinKdfIterations = 2;
        public const int MaxKdfIterations = 10;
        public const int MinKdfMemoryKiB = 19 * 1024;
        public const int MaxKdfMemoryKiB = 256 * 1024;
    }

    public static class PaginationConstants
    {
        public const int MaxPageSize = 100;
    }

    public static class ErrorMessages
    {
        public const string FileSizeRange = "File size must be non-negative";
        public const string Required = "This field is required";
    }
}