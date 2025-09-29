import React, { useState, useRef, useEffect } from 'react';
import { ChatMessage } from '../types/chat';
import { chatApi } from '../api/chatApi';
import MessageBubble from './MessageBubble';

const Chat: React.FC = () => {
  const [messages, setMessages] = useState<ChatMessage[]>([]);
  const [inputMessage, setInputMessage] = useState('');
  const [isLoading, setIsLoading] = useState(false);
  const [sessionId] = useState(() => `session-${Date.now()}-${Math.random().toString(36).substr(2, 9)}`);
  const messagesEndRef = useRef<HTMLDivElement>(null);

  const scrollToBottom = () => {
    messagesEndRef.current?.scrollIntoView({ behavior: 'smooth' });
  };

  useEffect(() => {
    scrollToBottom();
  }, [messages]);

  useEffect(() => {
    // Add welcome message
    const welcomeMessage: ChatMessage = {
      id: 'welcome',
      message: 'Hello! I can help you with login or booking. Try saying "I want to log in" or "I need to book an appointment". You can also ask me anything!',
      isUser: false,
      timestamp: new Date(),
    };
    setMessages([welcomeMessage]);
  }, []);

  const handleSendMessage = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!inputMessage.trim() || isLoading) return;

    const userMessage: ChatMessage = {
      id: `user-${Date.now()}`,
      message: inputMessage,
      isUser: true,
      timestamp: new Date(),
    };

    setMessages(prev => [...prev, userMessage]);
    setInputMessage('');
    setIsLoading(true);

    try {
      const response = await chatApi.sendMessage({
        message: inputMessage,
        sessionId: sessionId,
      });

      const botMessage: ChatMessage = {
        id: `bot-${Date.now()}`,
        message: response.message,
        isUser: false,
        timestamp: new Date(),
        intent: response.intent,
        isComplete: response.isComplete,
        collectedData: response.collectedData,
      };

      setMessages(prev => [...prev, botMessage]);

      // If the response indicates clear intent, clear the messages
      if (response.intent === 'clear' || response.message.toLowerCase().includes('cleared')) {
        setTimeout(() => {
          setMessages([{
            id: 'welcome-after-clear',
            message: 'Hello! How can I help you today?',
            isUser: false,
            timestamp: new Date(),
          }]);
        }, 2000);
      }
      
      // If the response indicates logout intent, clear the messages
      if (response.intent === 'logout' || response.message.toLowerCase().includes('logged out')) {
        setTimeout(() => {
          setMessages([{
            id: 'welcome-after-logout',
            message: 'Hello! How can I help you today?',
            isUser: false,
            timestamp: new Date(),
          }]);
        }, 2000);
      }
    } catch (error: any) {
      const errorMessage: ChatMessage = {
        id: `error-${Date.now()}`,
        message: error.message || 'Sorry, I encountered an error. Please try again.',
        isUser: false,
        timestamp: new Date(),
      };
      setMessages(prev => [...prev, errorMessage]);
    } finally {
      setIsLoading(false);
    }
  };

  const handleKeyPress = (e: React.KeyboardEvent) => {
    if (e.key === 'Enter' && !e.shiftKey) {
      e.preventDefault();
      handleSendMessage(e);
    }
  };

  const handleClearChat = () => {
    setMessages([{
      id: 'welcome-after-clear',
      message: 'Hello! How can I help you today?',
      isUser: false,
      timestamp: new Date(),
    }]);
  };

  return (
    <div className="bg-white rounded-lg shadow-lg overflow-hidden">
      {/* Chat Header */}
      <div className="bg-primary-500 text-white px-6 py-4">
        <h2 className="text-lg font-semibold">Agentic Chatbot</h2>
        <p className="text-sm text-primary-100">Session: {sessionId.slice(-8)}</p>
      </div>

      {/* Messages Container */}
      <div className="h-96 overflow-y-auto p-6 space-y-4">
        {messages.map((message) => (
          <MessageBubble key={message.id} message={message} />
        ))}
        {isLoading && (
          <div className="flex justify-start">
            <div className="bg-gray-100 text-gray-600 px-4 py-2 rounded-lg rounded-bl-none">
              <div className="flex items-center space-x-2">
                <div className="animate-spin rounded-full h-4 w-4 border-b-2 border-primary-500"></div>
                <span className="text-sm">Thinking...</span>
              </div>
            </div>
          </div>
        )}
        <div ref={messagesEndRef} />
      </div>

      {/* Input Form */}
      <form onSubmit={handleSendMessage} className="border-t border-gray-200 p-4">
        <div className="flex space-x-2">
          <input
            type="text"
            value={inputMessage}
            onChange={(e) => setInputMessage(e.target.value)}
            onKeyPress={handleKeyPress}
            placeholder="Type your message here..."
            className="flex-1 px-4 py-2 border border-gray-300 rounded-lg focus:outline-none focus:ring-2 focus:ring-primary-500 focus:border-transparent"
            disabled={isLoading}
          />
          <button
            type="submit"
            disabled={!inputMessage.trim() || isLoading}
            className="px-6 py-2 bg-primary-500 text-white rounded-lg hover:bg-primary-600 focus:outline-none focus:ring-2 focus:ring-primary-500 focus:ring-offset-2 disabled:opacity-50 disabled:cursor-not-allowed transition-colors"
          >
            {isLoading ? 'Sending...' : 'Send'}
          </button>
        </div>
      </form>

      {/* Quick Actions */}
      <div className="border-t border-gray-200 p-4 bg-gray-50">
        <p className="text-sm text-gray-600 mb-2">Quick actions:</p>
        <div className="flex space-x-2">
          <button
            onClick={() => setInputMessage('I want to log in')}
            className="px-3 py-1 text-xs bg-blue-100 text-blue-700 rounded-full hover:bg-blue-200 transition-colors"
          >
            Login
          </button>
          <button
            onClick={() => setInputMessage('I need to book an appointment')}
            className="px-3 py-1 text-xs bg-green-100 text-green-700 rounded-full hover:bg-green-200 transition-colors"
          >
            Book Appointment
          </button>
          <button
            onClick={() => setInputMessage('logout')}
            className="px-3 py-1 text-xs bg-red-100 text-red-700 rounded-full hover:bg-red-200 transition-colors"
          >
            Logout
          </button>
          <button
            onClick={handleClearChat}
            className="px-3 py-1 text-xs bg-gray-100 text-gray-700 rounded-full hover:bg-gray-200 transition-colors"
          >
            Clear
          </button>
        </div>
      </div>
    </div>
  );
};

export default Chat;
