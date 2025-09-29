import React from 'react';
import { ChatMessage } from '../types/chat';

interface MessageBubbleProps {
  message: ChatMessage;
}

const MessageBubble: React.FC<MessageBubbleProps> = ({ message }) => {
  const isUser = message.isUser;
  
  return (
    <div className={`flex ${isUser ? 'justify-end' : 'justify-start'} mb-4`}>
      <div
        className={`max-w-xs lg:max-w-md px-4 py-2 rounded-lg ${
          isUser
            ? 'bg-primary-500 text-white rounded-br-none'
            : 'bg-white text-gray-800 border border-gray-200 rounded-bl-none shadow-sm'
        }`}
      >
        <p className="text-sm">{message.message}</p>
        {message.intent && !isUser && (
          <div className="mt-2 text-xs opacity-75">
            Intent: {message.intent}
          </div>
        )}
        {message.collectedData && Object.keys(message.collectedData).length > 0 && !isUser && (
          <div className="mt-2 text-xs opacity-75">
            Collected: {Object.entries(message.collectedData).map(([key, value]) => `${key}: ${value}`).join(', ')}
          </div>
        )}
        <div className={`text-xs mt-1 ${isUser ? 'text-primary-100' : 'text-gray-500'}`}>
          {message.timestamp.toLocaleTimeString()}
        </div>
      </div>
    </div>
  );
};

export default MessageBubble;
