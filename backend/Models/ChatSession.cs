namespace AgenticAPI.Models
{
    public class ChatSession
    {
        public string SessionId { get; set; } = string.Empty;
        public string Intent { get; set; } = string.Empty;
        public Dictionary<string, string> CollectedData { get; set; } = new Dictionary<string, string>();
        public List<string> RequiredFields { get; set; } = new List<string>();
        public bool IsComplete { get; set; }
        public DateTime LastActivity { get; set; } = DateTime.UtcNow;
    }
}
