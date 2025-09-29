using AgenticAPI.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace AgenticAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly ILogger<AuthController> _logger;
        private readonly IConfiguration _configuration;

        public AuthController(ILogger<AuthController> logger, IConfiguration configuration)
        {
            _logger = logger;
            _configuration = configuration;
        }

        [HttpPost("login")]
        public async Task<ActionResult<object>> Login([FromBody] LoginRequest request)
        {
            try
            {
                // Simulate API call delay
                await Task.Delay(1000);

                // Mock authentication logic
                if (string.IsNullOrEmpty(request.Username) || string.IsNullOrEmpty(request.Password))
                {
                    return BadRequest(new { success = false, message = "Username and password are required" });
                }

                // Simple mock validation
                if (request.Username == "admin" && request.Password == "password")
                {
                    _logger.LogInformation("User {Username} logged in successfully", request.Username);
                    
                    // Generate JWT token
                    var token = GenerateJwtToken(request.Username);
                    
                    return Ok(new { 
                        success = true, 
                        message = "Login successful", 
                        token = token,
                        user = new { username = request.Username }
                    });
                }

                _logger.LogWarning("Failed login attempt for username: {Username}", request.Username);
                return Unauthorized(new { success = false, message = "Invalid credentials" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during login for username: {Username}", request.Username);
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        [HttpPost("logout")]
        public ActionResult<object> Logout()
        {
            // In a real application, you might want to blacklist the token
            // For now, we'll just return success
            return Ok(new { success = true, message = "Logged out successfully" });
        }

        [HttpGet("verify")]
        public ActionResult<object> VerifyToken()
        {
            // This endpoint is protected by JWT authentication
            var username = User.FindFirst(ClaimTypes.Name)?.Value;
            return Ok(new { 
                success = true, 
                message = "Token is valid", 
                user = new { username = username }
            });
        }

        private string GenerateJwtToken(string username)
        {
            var tokenHandler = new JwtSecurityTokenHandler();
            var key = Encoding.UTF8.GetBytes("YourSuperSecretKeyThatIsAtLeast32CharactersLong!");
            
            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.Name, username),
                    new Claim(ClaimTypes.NameIdentifier, username)
                }),
                Expires = DateTime.UtcNow.AddHours(24),
                SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256Signature)
            };

            var token = tokenHandler.CreateToken(tokenDescriptor);
            return tokenHandler.WriteToken(token);
        }
    }
}
