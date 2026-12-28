namespace OfflineAIAssistant.Models;

public static class DBValues
{
    public static class CommercialUse
        {
            public const string Allowed = "allowed";
            public const string Restricted = "restricted";
            public const string Prohibited = "prohibited";
            public const string Unverified = "unverified";
        }

    public static class ModelType
        { 
            public const string Chat = "chat";
            public const string Embedding = "embedding";
            public const string Vision = "vision";
        }

    public static class ModelFormat
        { 
            public const string Gguf = "gguf";
        }

    public static class ModelStatus
        {
            public const string Downloading = "downloading";
            public const string Verifying = "verifying";
            public const string Installed = "installed";
            public const string Failed = "failed";
        }

    public static class MessageRole
        {
            public const string System = "system";
            public const string User = "user";
            public const string Assistant = "assistant";
        }
    public static class MessageStatus
        {
            public const string Complete = "complete";
            public const string Streaming = "streaming";
            public const string Cancelled = "cancelled";
            public const string Error = "error";
        }
    public static class DocumentType
        {
        public const string Txt = "txt";
        public const string MarkDown = "md";
        public const string Pdf = "pdf";
        public const string Jpeg = "jpg";
        public const string Png = "png";
        }
    public static class DocumentStatus
    {
        public const string Imported = "imported";
        public const string Extracted = "extracted";
        public const string Failed = "failed";
    }
}

