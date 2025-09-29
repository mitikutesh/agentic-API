namespace AgenticAPI.Models
{
    public class ChatResponse
    {
        public string Message { get; set; } = string.Empty;
        public string Intent { get; set; } = string.Empty;
        public bool IsComplete { get; set; }
        public Dictionary<string, string> CollectedData { get; set; } = new Dictionary<string, string>();
    }
}
