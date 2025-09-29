export interface ChatMessage {
  id: string;
  message: string;
  isUser: boolean;
  timestamp: Date;
  intent?: string;
  isComplete?: boolean;
  collectedData?: Record<string, string>;
}

export interface ChatRequest {
  message: string;
  sessionId: string;
}

export interface ChatResponse {
  message: string;
  intent: string;
  isComplete: boolean;
  collectedData: Record<string, string>;
}
