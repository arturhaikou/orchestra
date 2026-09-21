import React, { useEffect, useRef, useState } from 'react';
import { Send, X } from 'lucide-react';
import { sendJobMessage } from '../../services/jobService';

interface InlineJobMessageProps {
  jobId: string;
  onSent: () => void;
  onClose: () => void;
}

const InlineJobMessage: React.FC<InlineJobMessageProps> = ({ jobId, onSent, onClose }) => {
  const [content, setContent] = useState('');
  const [sending, setSending] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const textareaRef = useRef<HTMLTextAreaElement>(null);

  useEffect(() => {
    textareaRef.current?.focus();
  }, []);

  useEffect(() => {
    if (textareaRef.current) {
      textareaRef.current.style.height = 'auto';
      textareaRef.current.style.height = `${textareaRef.current.scrollHeight}px`;
    }
  }, [content]);

  const handleSend = async () => {
    const trimmed = content.trim();
    if (!trimmed || sending) return;
    setSending(true);
    setError(null);
    try {
      await sendJobMessage(jobId, trimmed);
      onSent();
      onClose();
    } catch {
      setError('Failed to send message. Please try again.');
      setSending(false);
    }
  };

  const handleKeyDown = (e: React.KeyboardEvent) => {
    if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) {
      e.preventDefault();
      handleSend();
    }
    if (e.key === 'Escape') {
      onClose();
    }
  };

  const handleBackdropClick = (e: React.MouseEvent) => {
    if (e.target === e.currentTarget) onClose();
  };

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-black/60"
      onClick={handleBackdropClick}
    >
      <div className="bg-surface border border-border rounded-xl shadow-xl w-full max-w-lg mx-4 p-5">
        <div className="flex items-center justify-between mb-4">
          <h2 className="text-sm font-semibold text-text">Send a Follow-up</h2>
          <button
            onClick={onClose}
            className="text-textMuted hover:text-text transition-colors"
          >
            <X className="w-4 h-4" />
          </button>
        </div>
        <textarea
          ref={textareaRef}
          value={content}
          onChange={e => setContent(e.target.value)}
          onKeyDown={handleKeyDown}
          placeholder="Describe what to fix or continue… (Ctrl+Enter to send)"
          disabled={sending}
          rows={4}
          className="w-full bg-black/20 border border-border rounded-lg px-3 py-2 text-sm
                     text-text placeholder-textMuted resize-none focus:outline-none
                     focus:ring-1 focus:ring-indigo-500 disabled:opacity-50 mb-3"
        />
        {error && <p className="text-red-400 text-xs mb-3">{error}</p>}
        <div className="flex justify-end gap-2">
          <button
            onClick={onClose}
            className="text-textMuted hover:text-text text-sm px-3 py-1.5 rounded-lg transition-colors"
          >
            Cancel
          </button>
          <button
            onClick={handleSend}
            disabled={!content.trim() || sending}
            className="flex items-center gap-1.5 bg-indigo-600 hover:bg-indigo-500
                       disabled:opacity-40 disabled:cursor-not-allowed
                       text-white text-sm font-medium px-3 py-1.5 rounded-lg
                       transition-colors"
          >
            <Send className="w-4 h-4" />
            {sending ? 'Sending…' : 'Send'}
          </button>
        </div>
      </div>
    </div>
  );
};

export default InlineJobMessage;
