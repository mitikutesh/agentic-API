namespace AgenticAPI.Models
{
    public class BookingRequest
    {
        public string Date { get; set; } = string.Empty;
        public string Time { get; set; } = string.Empty;
        public string Service { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
    }
}
