namespace BlueNamer.Models
{
    public sealed class RenameResult
    {
        private RenameResult(bool success, string message, string? errorDetail = null)
        {
            Success = success;
            Message = message;
            ErrorDetail = errorDetail;
        }

        public bool Success { get; }
        public string Message { get; }
        public string? ErrorDetail { get; }

        public static RenameResult Ok(string message) => new(true, message);

        public static RenameResult Fail(string message, string? errorDetail = null) =>
            new(false, message, errorDetail);
    }
}
