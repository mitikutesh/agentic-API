#!/bin/bash

# Ollama Setup Script for AgenticAPI
# This script sets up Ollama with the required model

echo "🚀 Setting up Ollama for AgenticAPI..."

# Check if Docker is running
if ! docker info > /dev/null 2>&1; then
    echo "❌ Docker is not running. Please start Docker and try again."
    exit 1
fi

# Start Ollama container
echo "📦 Starting Ollama container..."
docker-compose up -d ollama

# Wait for Ollama to be ready
echo "⏳ Waiting for Ollama to be ready..."
timeout=60
counter=0
while ! curl -s http://localhost:11434/api/tags > /dev/null 2>&1; do
    if [ $counter -eq $timeout ]; then
        echo "❌ Ollama failed to start within $timeout seconds"
        exit 1
    fi
    echo "   Waiting... ($counter/$timeout)"
    sleep 2
    counter=$((counter + 2))
done

echo "✅ Ollama is ready!"

# Pull the required model
echo "📥 Pulling Llama 3.2 3B model..."
docker exec ollama ollama pull llama3.2:3b

if [ $? -eq 0 ]; then
    echo "✅ Model pulled successfully!"
else
    echo "❌ Failed to pull model. Please check your internet connection."
    exit 1
fi

# Test the model
echo "🧪 Testing the model..."
test_response=$(docker exec ollama ollama run llama3.2:3b "Hello" 2>/dev/null)

if [ $? -eq 0 ]; then
    echo "✅ Model test successful!"
else
    echo "❌ Model test failed"
    exit 1
fi

echo ""
echo "🎉 Ollama setup complete!"
echo ""
echo "📋 Next steps:"
echo "1. Run 'docker-compose up --build' to start the full application"
echo "2. Open http://localhost:3000 in your browser"
echo "3. Login with username: admin, password: password"
echo "4. Start chatting!"
echo ""
echo "🔧 Available models:"
echo "- llama3.2:3b (default, recommended)"
echo "- llama3.2:1b (faster, less accurate)"
echo "- llama3.2:8b (slower, more accurate)"
echo ""
echo "To change the model, edit backend/appsettings.json:"
echo '  "Ollama": {'
echo '    "BaseUrl": "http://ollama:11434",'
echo '    "Model": "llama3.2:3b"'
echo '  }'
