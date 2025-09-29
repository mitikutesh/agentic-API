using AgenticAPI.Models;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace AgenticAPI.Services
{
    public interface IChatService
    {
        Task<ChatResponse> ProcessMessageAsync(ChatRequest request);
    }

    public class ChatService : IChatService
    {
        private readonly IMemoryCache _cache;
        private readonly ILogger<ChatService> _logger;
        private readonly HttpClient _httpClient;
        private readonly IConfiguration _configuration;

        public ChatService(IMemoryCache cache, ILogger<ChatService> logger, HttpClient httpClient, IConfiguration configuration)
        {
            _cache = cache;
            _logger = logger;
            _httpClient = httpClient;
            _configuration = configuration;
        }

        public async Task<ChatResponse> ProcessMessageAsync(ChatRequest request)
        {
            var session = GetOrCreateSession(request.SessionId);
            var message = request.Message.ToLower().Trim();

            // Always check for clear intent first, regardless of existing session state
            var detectedIntent = await DetectIntentAsync(message);
            if (detectedIntent == "clear")
            {
                _cache.Remove(request.SessionId);
                return new ChatResponse
                {
                    Message = "Conversation cleared! How can I help you today?",
                    Intent = "clear",
                    IsComplete = true,
                    CollectedData = new Dictionary<string, string>()
                };
            }

            // Check for logout intent first, regardless of current session state
            if (detectedIntent == "logout")
            {
                session.Intent = "logout";
                session.RequiredFields = new List<string>();
                var result = ExecuteLogout(session);
                return new ChatResponse
                {
                    Message = result,
                    Intent = "",
                    IsComplete = true,
                    CollectedData = new Dictionary<string, string>()
                };
            }

            // Detect intent if not already set
            if (string.IsNullOrEmpty(session.Intent))
            {
                session.Intent = detectedIntent;
                
                if (session.Intent == "login")
                {
                    session.RequiredFields = new List<string> { "username", "password" };
                }
                else if (session.Intent == "logout")
                {
                    session.RequiredFields = new List<string>(); // No required fields for logout
                }
                else if (session.Intent == "booking")
                {
                    // Check if user is logged in before setting booking requirements
                    if (!session.CollectedData.ContainsKey("username") || string.IsNullOrEmpty(session.CollectedData["username"]))
                    {
                        // User is not logged in, redirect to login
                        session.Intent = "login";
                        session.RequiredFields = new List<string> { "username", "password" };
                        return new ChatResponse
                        {
                            Message = "You need to log in first before you can make a booking. Please provide your username.",
                            Intent = "login",
                            IsComplete = false,
                            CollectedData = session.CollectedData
                        };
                    }
                    else
                    {
                        session.RequiredFields = new List<string> { "date", "time", "service", "customerName" };
                    }
                }
                else if (session.Intent == "general")
                {
                    // Check if user is logged in before allowing general questions
                    if (!session.CollectedData.ContainsKey("username") || string.IsNullOrEmpty(session.CollectedData["username"]))
                    {
                        // User is not logged in, redirect to login
                        session.Intent = "login";
                        session.RequiredFields = new List<string> { "username", "password" };
                        return new ChatResponse
                        {
                            Message = "You need to log in first before you can use the chat. Please provide your username.",
                            Intent = "login",
                            IsComplete = false,
                            CollectedData = session.CollectedData
                        };
                    }
                    else
                    {
                        session.RequiredFields = new List<string>(); // No required fields for general
                    }
                }
            }

            // Extract data from message
            ExtractDataFromMessage(message, session);

            // Check if all required fields are collected
            var missingFields = session.RequiredFields.Where(field => !session.CollectedData.ContainsKey(field)).ToList();

            // Special check for booking sessions - ensure user is still logged in
            if (session.Intent == "booking" && (!session.CollectedData.ContainsKey("username") || string.IsNullOrEmpty(session.CollectedData["username"])))
            {
                // User is no longer logged in, redirect to login
                session.Intent = "login";
                session.RequiredFields = new List<string> { "username", "password" };
                return new ChatResponse
                {
                    Message = "You need to log in first before you can make a booking. Please provide your username.",
                    Intent = "login",
                    IsComplete = false,
                    CollectedData = session.CollectedData
                };
            }

            if (missingFields.Any())
            {
                var response = new ChatResponse
                {
                    Message = GeneratePromptForMissingFields(missingFields, session.Intent),
                    Intent = session.Intent,
                    IsComplete = false,
                    CollectedData = session.CollectedData
                };
                UpdateSession(session);
                return response;
            }

            // All data collected, proceed with API call
            try
            {
                var result = await ExecuteIntentAction(session, request.Message);
                session.IsComplete = true;
                
                // Clear session after successful completion to allow new conversations
                if (session.Intent == "booking")
                {
                    _cache.Remove(session.SessionId);
                }
                else if (session.Intent == "login")
                {
                    // After login, reset intent to allow new conversations but keep login data
                    session.Intent = "";
                    session.RequiredFields.Clear();
                    UpdateSession(session);
                }
                else
                {
                    UpdateSession(session);
                }

                return new ChatResponse
                {
                    Message = result,
                    Intent = session.Intent,
                    IsComplete = true,
                    CollectedData = session.CollectedData
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error executing intent action for session {SessionId}", session.SessionId);
                return new ChatResponse
                {
                    Message = "Sorry, there was an error processing your request. Please try again.",
                    Intent = session.Intent,
                    IsComplete = false,
                    CollectedData = session.CollectedData
                };
            }
        }

        private ChatSession GetOrCreateSession(string sessionId)
        {
            if (_cache.TryGetValue(sessionId, out ChatSession? session))
            {
                return session!;
            }

            return new ChatSession { SessionId = sessionId };
        }

        private void UpdateSession(ChatSession session)
        {
            session.LastActivity = DateTime.UtcNow;
            _cache.Set(session.SessionId, session, TimeSpan.FromHours(1));
        }

        private async Task<string> DetectIntentAsync(string message)
        {
            try
            {
                _logger.LogInformation("Detecting intent for message: '{Message}'", message);
                
                // Try Ollama LLM first
                var intent = await OllamaIntentDetection(message);
                _logger.LogInformation("Detected intent: {Intent}", intent);
                return intent;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in LLM intent detection, falling back to local patterns");
                return FallbackIntentDetection(message);
            }
        }

        private async Task<string> OllamaIntentDetection(string message)
        {
            try
            {
                _logger.LogInformation("Using Ollama LLM for intent detection");
                
                // Create a more comprehensive prompt for intent classification
                var prompt = $@"You are an intelligent assistant that classifies user messages into specific intents. 

Classify this user message into one of these intents:
- login: User wants to log in, sign in, authenticate, access account, provide credentials, or anything related to authentication
- logout: User wants to log out, sign out, exit, disconnect, or end their session
- booking: User wants to book, schedule, make an appointment, reserve something, or anything related to scheduling/reservations
- clear: User wants to clear, reset, start over, restart conversation, or begin fresh
- general: Any other message that doesn't fit the above categories (questions, greetings, help requests, etc.)

User message: ""{message}""

Think step by step:
1. What is the user trying to accomplish?
2. Which intent best matches their goal?
3. If unsure, choose the most likely intent based on keywords and context.

Respond with ONLY the intent name (login, logout, booking, clear, or general):";

                var requestBody = new
                {
                    model = _configuration["Ollama:Model"] ?? "llama3.2:3b",
                    prompt = prompt,
                    stream = false,
                    options = new
                    {
                        temperature = 0.1,
                        top_p = 0.9,
                        max_tokens = 20
                    }
                };

                var json = JsonSerializer.Serialize(requestBody);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                // Get Ollama base URL from configuration
                var baseUrl = _configuration["Ollama:BaseUrl"] ?? "http://localhost:11434";
                var apiUrl = $"{baseUrl}/api/generate";

                // Clear any existing authorization headers
                _httpClient.DefaultRequestHeaders.Authorization = null;

                var response = await _httpClient.PostAsync(apiUrl, content);

                if (response.IsSuccessStatusCode)
                {
                    var responseContent = await response.Content.ReadAsStringAsync();
                    _logger.LogInformation("Ollama LLM response: {Response}", responseContent);
                    
                    // Parse the response and extract intent
                    var intent = ExtractIntentFromOllamaResponse(responseContent);
                    _logger.LogInformation("LLM detected intent: {Intent}", intent);
                    return intent;
                }
                else
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    _logger.LogWarning("Ollama API call failed with status: {StatusCode}, Error: {Error}", 
                        response.StatusCode, errorContent);
                    throw new Exception($"Ollama API failed: {response.StatusCode}");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling Ollama LLM");
                throw; // Re-throw to trigger fallback
            }
        }

        private string ExtractIntentFromOllamaResponse(string responseContent)
        {
            try
            {
                // Parse JSON response from Ollama
                var jsonDoc = JsonDocument.Parse(responseContent);
                var responseElement = jsonDoc.RootElement.GetProperty("response");
                var generatedText = responseElement.GetString();
                
                if (string.IsNullOrEmpty(generatedText))
                {
                    _logger.LogWarning("Empty response from Ollama LLM");
                    return "general";
                }
                
                _logger.LogInformation("Ollama generated text: {GeneratedText}", generatedText);
                
                // Extract intent from the generated text
                var lowerText = generatedText.ToLower().Trim();
                
                // Look for intent keywords in the response
                if (lowerText.Contains("login") || lowerText.Contains("sign in"))
                    return "login";
                if (lowerText.Contains("logout") || lowerText.Contains("sign out"))
                    return "logout";
                if (lowerText.Contains("booking") || lowerText.Contains("book") || lowerText.Contains("appointment"))
                    return "booking";
                if (lowerText.Contains("clear") || lowerText.Contains("reset") || lowerText.Contains("start over"))
                    return "clear";
                if (lowerText.Contains("general"))
                    return "general";
                
                // If we can't determine the intent, default to general instead of unknown
                return "general";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error parsing Ollama LLM response: {Response}", responseContent);
                return "general";
            }
        }



        private string FallbackIntentDetection(string message)
        {
            _logger.LogInformation("Using enhanced fallback intent detection for message: '{Message}'", message);
            
            var lowerMessage = message.ToLower().Trim();
            
            // Enhanced pattern matching with scoring system
            var loginScore = CalculateIntentScore(lowerMessage, new[]
            {
                "login", "log in", "sign in", "signin", "authenticate", "authentication",
                "access my account", "access account", "my account", "account access",
                "i want to log", "i need to log", "let me log", "can i log",
                "username", "password", "credentials", "login credentials",
                "i'm trying to log", "trying to access", "need to access",
                "log me in", "sign me in", "i want to access", "i need to access",
                "let me access", "can i access", "i'd like to log", "i would like to log"
            });
            
            var bookingScore = CalculateIntentScore(lowerMessage, new[]
            {
                "book", "booking", "appointment", "schedule", "scheduled", "reserve", "reservation",
                "i want to book", "i need to book", "can i book", "let me book",
                "make an appointment", "schedule an appointment", "set up appointment",
                "i'd like to book", "i would like to book", "book something",
                "schedule something", "reserve something", "make a reservation",
                "book a time", "schedule a time", "appointment time", "book a slot",
                "reserve a slot", "book a meeting", "schedule a meeting", "book a session",
                "i want to schedule", "i need to schedule", "can i schedule",
                "i want to reserve", "i need to reserve", "can i reserve"
            });
            
            var logoutScore = CalculateIntentScore(lowerMessage, new[]
            {
                "logout", "log out", "sign out", "signout", "exit", "disconnect", "end session",
                "i want to logout", "i need to logout", "let me logout", "can i logout",
                "i want to sign out", "i need to sign out", "let me sign out", "can i sign out",
                "i'm logging out", "i'm signing out", "i want to exit", "i need to exit",
                "log me out", "sign me out", "i want to disconnect", "i need to disconnect"
            });
            
            var clearScore = CalculateIntentScore(lowerMessage, new[]
            {
                "clear", "reset", "start over", "restart", "begin again", "new conversation",
                "let me start over", "i want to start over", "can we start over",
                "forget everything", "clear everything", "reset conversation",
                "new chat", "fresh start", "start fresh", "clear chat",
                "restart conversation", "begin new", "start new", "clear all"
            });
            
            _logger.LogInformation("Intent scores - Login: {LoginScore}, Logout: {LogoutScore}, Booking: {BookingScore}, Clear: {ClearScore}", 
                loginScore, logoutScore, bookingScore, clearScore);
            
            // Determine intent based on highest score
            if (clearScore > loginScore && clearScore > logoutScore && clearScore > bookingScore && clearScore > 0.1)
                return "clear";
            
            if (logoutScore > loginScore && logoutScore > bookingScore && logoutScore > 0.1)
                return "logout";
            
            if (loginScore > bookingScore && loginScore > 0.1)
                return "login";
            
            if (bookingScore > 0.1)
                return "booking";
            
            // Additional context-based detection
            if (lowerMessage.Contains("help me") && (lowerMessage.Contains("book") || lowerMessage.Contains("schedule")))
                return "booking";
            
            if (lowerMessage.Contains("help me") && (lowerMessage.Contains("log") || lowerMessage.Contains("access")))
                return "login";
            
            if (lowerMessage.Contains("can you help") && (lowerMessage.Contains("book") || lowerMessage.Contains("appointment")))
                return "booking";
            
            if (lowerMessage.Contains("can you help") && (lowerMessage.Contains("log") || lowerMessage.Contains("access")))
                return "login";
                
            // Default to general instead of unknown
            return "general";
        }
        
        private double CalculateIntentScore(string message, string[] patterns)
        {
            var score = 0.0;
            
            foreach (var pattern in patterns)
            {
                if (message.Contains(pattern))
                {
                    // Give higher score for longer patterns
                    var patternWords = pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
                    score += patternWords * 0.2;
                    
                    // Bonus for exact phrase matches
                    if (message.StartsWith(pattern) || message.EndsWith(pattern))
                    {
                        score += 0.3;
                    }
                    
                    // Bonus for word boundary matches
                    if (message.Contains($" {pattern} ") || message.StartsWith($"{pattern} ") || message.EndsWith($" {pattern}"))
                    {
                        score += 0.1;
                    }
                    
                    // Extra bonus for complete phrase matches
                    if (message == pattern)
                    {
                        score += 0.5;
                    }
                }
            }
            
            return score;
        }

        private void ExtractDataFromMessage(string message, ChatSession session)
        {
            _logger.LogInformation("ExtractDataFromMessage called with message: '{Message}', intent: '{Intent}', hasUsername: {HasUsername}, hasPassword: {HasPassword}", 
                message, session.Intent, session.CollectedData.ContainsKey("username"), session.CollectedData.ContainsKey("password"));
            
            // Simple keyword extraction - in a real app, you'd use NLP
            if (session.Intent == "login")
            {
                // Check if username is missing and message doesn't contain keywords
                if (!session.CollectedData.ContainsKey("username"))
                {
                    _logger.LogInformation("Extracting username from message: '{Message}'", message);
                    _logger.LogInformation("Contains 'username': {ContainsUsername}, Contains 'user': {ContainsUser}, Length: {Length}", 
                        message.Contains("username"), message.Contains("user"), message.Length);
                    
                    if (message.Contains("username"))
                    {
                        _logger.LogInformation("Processing as username keyword");
                        var parts = message.Split(new[] { "username" }, StringSplitOptions.None);
                        if (parts.Length > 1)
                        {
                            var value = parts[1].Trim().Split(' ')[0];
                            session.CollectedData["username"] = value;
                            _logger.LogInformation("Set username from keyword to: '{Username}'", value);
                        }
                    }
                    else if (message.Contains("user") && message.Length > 4 && !message.StartsWith("user"))
                    {
                        _logger.LogInformation("Processing as user keyword");
                        var parts = message.Split(new[] { "user" }, StringSplitOptions.None);
                        if (parts.Length > 1 && !string.IsNullOrWhiteSpace(parts[1]))
                        {
                            var value = parts[1].Trim().Split(' ')[0];
                            session.CollectedData["username"] = value;
                            _logger.LogInformation("Set username from user keyword to: '{Username}'", value);
                        }
                        else
                        {
                            _logger.LogInformation("User keyword found but no value after it, treating as direct username");
                            session.CollectedData["username"] = message.Trim();
                            _logger.LogInformation("Set username to: '{Username}'", message.Trim());
                        }
                    }
                    else if (!message.Contains("log") && !message.Contains("login") && !message.Contains("sign") && 
                             !message.Contains("want") && !message.Contains("need") && !message.Contains("help") && 
                             !message.Contains("access") && !message.Contains("account") && !message.Contains("can you") &&
                             !message.Contains("i want to") && !message.Contains("i need to") && !message.Contains("let me"))
                    {
                        _logger.LogInformation("Processing as direct username");
                        // Only treat as username if it's not a login request phrase
                        session.CollectedData["username"] = message.Trim();
                        _logger.LogInformation("Set username to: '{Username}'", message.Trim());
                    }
                    else
                    {
                        _logger.LogInformation("Message contains login keywords, not treating as username: '{Message}'", message);
                    }
                }
                // Only check for password if username is already collected
                else if (!session.CollectedData.ContainsKey("password"))
                {
                    _logger.LogInformation("Extracting password from message: '{Message}'", message);
                    if (message.Contains("password") || message.Contains("pass"))
                    {
                        var parts = message.Split(new[] { "password", "pass" }, StringSplitOptions.None);
                        if (parts.Length > 1 && !string.IsNullOrWhiteSpace(parts[1]))
                        {
                            var value = parts[1].Trim().Split(' ')[0];
                            session.CollectedData["password"] = value;
                            _logger.LogInformation("Set password from keyword to: '{Password}'", value);
                        }
                        else
                        {
                            // If the message is just "password" or "pass", treat the whole message as the password
                            session.CollectedData["password"] = message.Trim();
                            _logger.LogInformation("Set password from keyword message to: '{Password}'", message.Trim());
                        }
                    }
                    else
                    {
                        // If username is already collected, treat the message as password
                        session.CollectedData["password"] = message.Trim();
                        _logger.LogInformation("Set password to: '{Password}'", message.Trim());
                    }
                }
            }
            else if (session.Intent == "booking")
            {
                // Check for missing fields and extract data
                if (!session.CollectedData.ContainsKey("date"))
                {
                    _logger.LogInformation("Extracting date from message: '{Message}'", message);
                    if (message.Contains("date"))
                    {
                        var parts = message.Split(new[] { "date" }, StringSplitOptions.None);
                        if (parts.Length > 1)
                        {
                            var value = parts[1].Trim().Split(' ')[0];
                            session.CollectedData["date"] = value;
                        }
                    }
                    else if (!message.Contains("book") && !message.Contains("appointment") && !message.Contains("schedule") && 
                             !message.Contains("reserve") && !message.Contains("reservation") && 
                             !message.Contains("help") && !message.Contains("can you") && !message.Contains("i want") && 
                             !message.Contains("i need") && !message.Contains("i would like"))
                    {
                        // Treat as date if it's not a booking request phrase
                        session.CollectedData["date"] = message.Trim();
                        _logger.LogInformation("Set date to: '{Date}'", message.Trim());
                    }
                }
                else if (!session.CollectedData.ContainsKey("time"))
                {
                    _logger.LogInformation("Extracting time from message: '{Message}'", message);
                    if (message.Contains("time"))
                    {
                        var parts = message.Split(new[] { "time" }, StringSplitOptions.None);
                        if (parts.Length > 1)
                        {
                            var value = parts[1].Trim().Split(' ')[0];
                            session.CollectedData["time"] = value;
                        }
                    }
                    else
                    {
                        // Treat as time if date is already collected
                        session.CollectedData["time"] = message.Trim();
                        _logger.LogInformation("Set time to: '{Time}'", message.Trim());
                    }
                }
                else if (!session.CollectedData.ContainsKey("service"))
                {
                    _logger.LogInformation("Extracting service from message: '{Message}'", message);
                    if (message.Contains("service"))
                    {
                        var parts = message.Split(new[] { "service" }, StringSplitOptions.None);
                        if (parts.Length > 1)
                        {
                            var value = parts[1].Trim().Split(' ')[0];
                            session.CollectedData["service"] = value;
                        }
                    }
                    else
                    {
                        // Treat as service if date and time are already collected
                        session.CollectedData["service"] = message.Trim();
                        _logger.LogInformation("Set service to: '{Service}'", message.Trim());
                    }
                }
                else if (!session.CollectedData.ContainsKey("customerName"))
                {
                    _logger.LogInformation("Extracting customer name from message: '{Message}'", message);
                    if (message.Contains("name"))
                    {
                        var parts = message.Split(new[] { "name" }, StringSplitOptions.None);
                        if (parts.Length > 1)
                        {
                            var value = parts[1].Trim().Split(' ')[0];
                            session.CollectedData["customerName"] = value;
                        }
                    }
                    else
                    {
                        // Treat as customer name if other fields are already collected
                        session.CollectedData["customerName"] = message.Trim();
                        _logger.LogInformation("Set customer name to: '{CustomerName}'", message.Trim());
                    }
                }
            }
        }

        private string GeneratePromptForMissingFields(List<string> missingFields, string intent)
        {
            if (intent == "login")
            {
                if (missingFields.Contains("username"))
                    return "Please provide your username.";
                if (missingFields.Contains("password"))
                    return "Please provide your password.";
            }
            else if (intent == "booking")
            {
                if (missingFields.Contains("date"))
                    return "What date would you like to book?";
                if (missingFields.Contains("time"))
                    return "What time would you like to book?";
                if (missingFields.Contains("service"))
                    return "What service would you like to book?";
                if (missingFields.Contains("customerName"))
                    return "What is your name?";
            }

            return "I need more information to help you. Please provide the missing details.";
        }

        private async Task<string> ExecuteIntentAction(ChatSession session, string originalMessage)
        {
            switch (session.Intent)
            {
                case "login":
                    return await ExecuteLogin(session);
                case "logout":
                    return ExecuteLogout(session);
                case "booking":
                    return await ExecuteBooking(session);
                case "general":
                    return await ExecuteGeneral(session, originalMessage);
                default:
                    return "I'm not sure how to help with that request.";
            }
        }

        private async Task<string> ExecuteLogin(ChatSession session)
        {
            var username = session.CollectedData["username"];
            var password = session.CollectedData["password"];

            try
            {
                // Simulate API call delay
                await Task.Delay(1000);

                // Mock authentication logic
                if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
                {
                    return "Username and password are required";
                }

                // Simple mock validation
                if (username == "admin" && password == "password")
                {
                    _logger.LogInformation("User {Username} logged in successfully", username);
                    return "Login successful! Welcome back.";
                }

                _logger.LogWarning("Failed login attempt for username: {Username}", username);
                return "Login failed. Please check your credentials and try again.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during login for username: {Username}", username);
                return "Unable to process login at this time. Please try again later.";
            }
        }

        private string ExecuteLogout(ChatSession session)
        {
            // Clear the session data to simulate logout
            session.CollectedData.Clear();
            session.Intent = "";
            session.RequiredFields.Clear();
            
            // Remove the session from cache to ensure it's completely cleared
            _cache.Remove(session.SessionId);
            
            _logger.LogInformation("User logged out from session: {SessionId}", session.SessionId);
            
            return "You have been logged out successfully. You can log in again anytime by saying 'I want to log in'.";
        }

        private async Task<string> ExecuteBooking(ChatSession session)
        {
            // Check if user is logged in (has username in session data)
            if (!session.CollectedData.ContainsKey("username") || string.IsNullOrEmpty(session.CollectedData["username"]))
            {
                return "You need to log in first before you can make a booking. Please say 'I want to log in' to authenticate.";
            }

            var date = session.CollectedData["date"];
            var time = session.CollectedData["time"];
            var service = session.CollectedData["service"];
            var customerName = session.CollectedData["customerName"];

            try
            {
                // Simulate API call delay
                await Task.Delay(1500);

                // Validate required fields
                if (string.IsNullOrEmpty(date) || 
                    string.IsNullOrEmpty(time) || 
                    string.IsNullOrEmpty(service) || 
                    string.IsNullOrEmpty(customerName))
                {
                    return "All booking fields are required";
                }

                // Mock booking logic
                var bookingId = Guid.NewGuid().ToString("N")[..8].ToUpper();
                
                _logger.LogInformation("Booking created: {BookingId} for {CustomerName} - {Service} on {Date} at {Time}", 
                    bookingId, customerName, service, date, time);

                return $"Booking confirmed! {service} on {date} at {time} for {customerName}. Booking ID: {bookingId}";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating booking for customer: {CustomerName}", customerName);
                return "Unable to process booking at this time. Please try again later.";
            }
        }

        private async Task<string> ExecuteGeneral(ChatSession session, string originalMessage)
        {
            try
            {
                _logger.LogInformation("Using Ollama LLM for general question: {Message}", originalMessage);
                
                // Create a prompt for general conversation
                var prompt = $@"You are a helpful assistant. The user has asked: ""{originalMessage}""

Please provide a helpful and informative response. If they're asking about hotels, restaurants, locations, or any other topics, provide useful information and suggestions. Be conversational and helpful.

User question: ""{originalMessage}""

Response:";

                var requestBody = new
                {
                    model = _configuration["Ollama:Model"] ?? "llama3.2:3b",
                    prompt = prompt,
                    stream = false,
                    options = new
                    {
                        temperature = 0.7,
                        top_p = 0.9,
                        max_tokens = 200
                    }
                };

                var json = JsonSerializer.Serialize(requestBody);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                // Get Ollama base URL from configuration
                var baseUrl = _configuration["Ollama:BaseUrl"] ?? "http://localhost:11434";
                var apiUrl = $"{baseUrl}/api/generate";

                // Clear any existing authorization headers
                _httpClient.DefaultRequestHeaders.Authorization = null;

                var response = await _httpClient.PostAsync(apiUrl, content);

                if (response.IsSuccessStatusCode)
                {
                    var responseContent = await response.Content.ReadAsStringAsync();
                    _logger.LogInformation("Ollama LLM general response: {Response}", responseContent);
                    
                    // Parse the response and extract the generated text
                    var jsonDoc = JsonDocument.Parse(responseContent);
                    var responseElement = jsonDoc.RootElement.GetProperty("response");
                    var generatedText = responseElement.GetString();
                    
                    if (!string.IsNullOrEmpty(generatedText))
                    {
                        return generatedText.Trim();
                    }
                }
                else
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    _logger.LogWarning("Ollama API call failed with status: {StatusCode}, Error: {Error}", 
                        response.StatusCode, errorContent);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calling Ollama LLM for general question");
            }
            
            // Fallback response if LLM fails
            return "I understand you're asking about something. I'm here to help you with login or booking. You can say 'I want to log in' to access your account, or 'I need to book an appointment' to make a reservation. How can I help you today?";
        }
    }
}
