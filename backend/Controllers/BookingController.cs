using AgenticAPI.Models;
using Microsoft.AspNetCore.Mvc;

namespace AgenticAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class BookingController : ControllerBase
    {
        private readonly ILogger<BookingController> _logger;

        public BookingController(ILogger<BookingController> logger)
        {
            _logger = logger;
        }

        [HttpPost("book")]
        public async Task<ActionResult<object>> Book([FromBody] BookingRequest request)
        {
            try
            {
                // Simulate API call delay
                await Task.Delay(1500);

                // Validate required fields
                if (string.IsNullOrEmpty(request.Date) || 
                    string.IsNullOrEmpty(request.Time) || 
                    string.IsNullOrEmpty(request.Service) || 
                    string.IsNullOrEmpty(request.CustomerName))
                {
                    return BadRequest(new { success = false, message = "All booking fields are required" });
                }

                // Mock booking logic
                var bookingId = Guid.NewGuid().ToString("N")[..8].ToUpper();
                
                _logger.LogInformation("Booking created: {BookingId} for {CustomerName} - {Service} on {Date} at {Time}", 
                    bookingId, request.CustomerName, request.Service, request.Date, request.Time);

                return Ok(new { 
                    success = true, 
                    message = "Booking confirmed", 
                    bookingId = bookingId,
                    details = new {
                        customerName = request.CustomerName,
                        service = request.Service,
                        date = request.Date,
                        time = request.Time
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating booking for customer: {CustomerName}", request.CustomerName);
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }
    }
}
