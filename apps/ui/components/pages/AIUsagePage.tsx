import React, { useState, useRef, useEffect, useMemo } from 'react';
import { Link, useParams } from 'react-router-dom';
import { BarChart, Bar, XAxis, YAxis, Tooltip, ResponsiveContainer, CartesianGrid, LineChart, Line, Legend } from 'recharts';
import { Bot, Hash, Loader2, ChevronDown, Check, Calendar, TrendingUp, TrendingDown, ArrowLeft } from 'lucide-react';
import { useAIUsage } from '../../hooks/useAIUsage';
import { AIUsageRecord, PROVIDER_LABELS } from '../../services/aiUsageService';

const PROVIDER_COLORS: Record<number, string> = {
  0: '#6366f1',
  1: '#22d3ee',
  2: '#10b981',
};

const SummaryCard: React.FC<{ label: string; value: string; icon: React.ReactNode; color: string }> = ({ label, value, icon, color }) => (
  <div className="bg-surface border border-border rounded-xl p-5 flex items-center gap-4">
    <div className={`p-3 rounded-lg bg-surface-alt ${color}`}>{icon}</div>
    <div>
      <div className="text-xs text-text-muted uppercase tracking-wider mb-1">{label}</div>
      <div className="text-2xl font-bold text-text">{value}</div>
    </div>
  </div>
);

const formatTokens = (n: number) =>
  n >= 1_000_000 ? `${(n / 1_000_000).toFixed(1)}M` : n >= 1_000 ? `${(n / 1_000).toFixed(1)}K` : String(n);

interface MultiSelectProps {
  label: string;
  options: { value: string; label: string }[];
  selected: Set<string>;
  onChange: (next: Set<string>) => void;
}

const MultiSelect: React.FC<MultiSelectProps> = ({ label, options, selected, onChange }) => {
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const handler = (e: MouseEvent) => {
      if (ref.current && !ref.current.contains(e.target as Node)) setOpen(false);
    };
    document.addEventListener('mousedown', handler);
    return () => document.removeEventListener('mousedown', handler);
  }, []);

  const toggle = (value: string) => {
    const next = new Set(selected);
    next.has(value) ? next.delete(value) : next.add(value);
    onChange(next);
  };

  const activeCount = selected.size < options.length ? selected.size : 0;

  return (
    <div ref={ref} className="relative">
      <button
        onClick={() => setOpen(!open)}
        className="flex items-center gap-2 px-3 py-2 bg-surface border border-border rounded-lg text-sm text-text hover:bg-surface-alt transition-colors"
      >
        <span>{label}</span>
        {activeCount > 0 && (
          <span className="bg-indigo-500 text-white text-xs rounded-full px-1.5 py-0.5 leading-none">{activeCount}</span>
        )}
        <ChevronDown className={`w-4 h-4 text-text-muted transition-transform ${open ? 'rotate-180' : ''}`} />
      </button>
      {open && (
        <div className="absolute top-full mt-1 left-0 z-10 bg-surface border border-border rounded-lg shadow-xl min-w-[160px] py-1">
          {options.map(opt => (
            <button
              key={opt.value}
              onClick={() => toggle(opt.value)}
              className="w-full flex items-center gap-2 px-3 py-2 text-sm text-text hover:bg-surface-alt transition-colors"
            >
              <div className={`w-4 h-4 rounded border flex items-center justify-center ${selected.has(opt.value) ? 'bg-indigo-500 border-indigo-500' : 'border-border'}`}>
                {selected.has(opt.value) && <Check className="w-3 h-3 text-white" />}
              </div>
              {opt.label}
            </button>
          ))}
        </div>
      )}
    </div>
  );
};

const buildModelChart = (records: AIUsageRecord[]) => {
  const byModel: Record<string, { inputTokens: number; outputTokens: number }> = {};
  for (const r of records) {
    if (!byModel[r.model]) byModel[r.model] = { inputTokens: 0, outputTokens: 0 };
    byModel[r.model].inputTokens += r.inputTokens ?? 0;
    byModel[r.model].outputTokens += r.outputTokens ?? 0;
  }
  return Object.entries(byModel).map(([model, stats]) => ({ model, ...stats }));
};

const buildTimelineChart = (records: AIUsageRecord[], activeProviders: number[]) => {
  const byHour: Record<string, Record<number, number>> = {};
  for (const r of records) {
    const hour = new Date(r.createdAt).toISOString().slice(0, 13);
    if (!byHour[hour]) byHour[hour] = {};
    byHour[hour][r.provider] = (byHour[hour][r.provider] ?? 0) + (r.inputTokens ?? 0) + (r.outputTokens ?? 0);
  }
  return Object.entries(byHour)
    .sort(([a], [b]) => a.localeCompare(b))
    .map(([hour, providerTokens]) => {
      const entry: Record<string, string | number> = { hour: hour.slice(11) + 'h' };
      for (const p of activeProviders) {
        entry[PROVIDER_LABELS[p] ?? String(p)] = providerTokens[p] ?? 0;
      }
      return entry;
    });
};

const DATE_PRESETS = [
  { label: '24h', days: 1 },
  { label: '7d', days: 7 },
  { label: '30d', days: 30 },
  { label: '90d', days: 90 },
  { label: 'All', days: null },
];

const daysAgo = (n: number) => {
  const d = new Date();
  d.setDate(d.getDate() - n);
  return d;
};

const AIUsagePage: React.FC = () => {
  const { workspaceId } = useParams<{ workspaceId: string }>();
  const [selectedDays, setSelectedDays] = useState<number | null>(7);
  const from = useMemo(
    () => selectedDays !== null ? daysAgo(selectedDays) : undefined,
    [selectedDays]
  );

  const { records, summary, isLoading, error } = useAIUsage(from, undefined, workspaceId);

  const allProviders = [...new Set(records.map(r => r.provider))].sort();
  const allModels = [...new Set(records.map(r => r.model))].sort();

  const [selectedProviders, setSelectedProviders] = useState<Set<string>>(() => new Set());
  const [selectedModels, setSelectedModels] = useState<Set<string>>(() => new Set());

  const activeProviders = selectedProviders.size > 0
    ? allProviders.filter(p => selectedProviders.has(String(p)))
    : allProviders;

  const activeModels = selectedModels.size > 0
    ? allModels.filter(m => selectedModels.has(m))
    : allModels;

  const filteredRecords = records.filter(r =>
    activeProviders.includes(r.provider) && activeModels.includes(r.model)
  );

  const totalTokens = filteredRecords.reduce((s, r) => s + (r.inputTokens ?? 0) + (r.outputTokens ?? 0), 0);
  const inputTokens = filteredRecords.reduce((s, r) => s + (r.inputTokens ?? 0), 0);
  const outputTokens = filteredRecords.reduce((s, r) => s + (r.outputTokens ?? 0), 0);
  const linesAdded = filteredRecords.reduce((s, r) => s + (r.linesAdded ?? 0), 0);
  const linesRemoved = filteredRecords.reduce((s, r) => s + (r.linesRemoved ?? 0), 0);

  const providerOptions = allProviders.map(p => ({ value: String(p), label: PROVIDER_LABELS[p] ?? String(p) }));
  const modelOptions = allModels.map(m => ({ value: m, label: m }));

  if (isLoading) {
    return (
      <div className="flex items-center justify-center h-64">
        <Loader2 className="w-8 h-8 animate-spin text-indigo-400" />
      </div>
    );
  }

  if (error) {
    return <div className="text-red-400 p-6">{error}</div>;
  }

  const modelData = buildModelChart(filteredRecords);
  const timelineData = buildTimelineChart(filteredRecords, activeProviders);

  return (
    <div className="p-6 space-y-6">
      <div className="flex items-center justify-between gap-4 flex-wrap">
        <div className="flex items-center gap-3">
          <Link
            to={`/workspaces/${workspaceId}/dashboard`}
            className="flex items-center gap-1.5 text-sm text-text-muted hover:text-text transition-colors"
          >
            <ArrowLeft className="w-4 h-4" />
            Dashboard
          </Link>
          <span className="text-border">·</span>
          <h1 className="text-2xl font-bold text-text">AI Usage</h1>
        </div>
        <div className="flex items-center gap-1 bg-surface border border-border rounded-lg p-1">
          <Calendar className="w-4 h-4 text-text-muted ml-1 mr-1" />
          {DATE_PRESETS.map(p => (
            <button
              key={p.days}
              onClick={() => setSelectedDays(p.days)}
              className={`px-3 py-1.5 rounded text-sm font-medium transition-colors ${
                selectedDays === p.days
                  ? 'bg-indigo-500 text-white'
                  : 'text-text-muted hover:text-text hover:bg-surface-alt'
              }`}
            >
              {p.label}
            </button>
          ))}
        </div>
      </div>

      {/* Summary cards */}
      <div className="grid grid-cols-2 sm:grid-cols-3 gap-4">
        <SummaryCard
          label={`Total Tokens (${DATE_PRESETS.find(p => p.days === selectedDays)?.label})`}
          value={formatTokens(totalTokens)}
          icon={<Hash className="w-5 h-5" />}
          color="text-indigo-400"
        />
        <SummaryCard
          label={`Input Tokens (${DATE_PRESETS.find(p => p.days === selectedDays)?.label})`}
          value={formatTokens(inputTokens)}
          icon={<Hash className="w-5 h-5" />}
          color="text-blue-400"
        />
        <SummaryCard
          label={`Output Tokens (${DATE_PRESETS.find(p => p.days === selectedDays)?.label})`}
          value={formatTokens(outputTokens)}
          icon={<Hash className="w-5 h-5" />}
          color="text-cyan-400"
        />
        <SummaryCard
          label={`API Calls (${DATE_PRESETS.find(p => p.days === selectedDays)?.label})`}
          value={summary ? String(summary.totalRecords) : String(filteredRecords.length)}
          icon={<Bot className="w-5 h-5" />}
          color="text-purple-400"
        />
        <SummaryCard
          label={`Lines Added (${DATE_PRESETS.find(p => p.days === selectedDays)?.label})`}
          value={`+${linesAdded.toLocaleString()}`}
          icon={<TrendingUp className="w-5 h-5" />}
          color="text-emerald-400"
        />
        <SummaryCard
          label={`Lines Removed (${DATE_PRESETS.find(p => p.days === selectedDays)?.label})`}
          value={`-${linesRemoved.toLocaleString()}`}
          icon={<TrendingDown className="w-5 h-5" />}
          color="text-red-400"
        />
      </div>

      {/* Filter bar */}
      {(allProviders.length > 0 || allModels.length > 0) && (
        <div className="flex items-center gap-3 flex-wrap">
          <span className="text-xs text-text-muted uppercase tracking-wider">Filter:</span>
          {allProviders.length > 1 && (
            <MultiSelect
              label="Provider"
              options={providerOptions}
              selected={selectedProviders}
              onChange={setSelectedProviders}
            />
          )}
          {allModels.length > 1 && (
            <MultiSelect
              label="Model"
              options={modelOptions}
              selected={selectedModels}
              onChange={setSelectedModels}
            />
          )}
          {(selectedProviders.size > 0 || selectedModels.size > 0) && (
            <button
              onClick={() => { setSelectedProviders(new Set()); setSelectedModels(new Set()); }}
              className="text-xs text-text-muted hover:text-text transition-colors underline"
            >
              Clear filters
            </button>
          )}
        </div>
      )}

      {/* Charts row */}
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
        {/* Tokens by model */}
        <div className="bg-surface border border-border rounded-xl p-5">
          <h2 className="text-sm font-semibold text-text-muted uppercase tracking-wider mb-4">Tokens by Model</h2>
          <ResponsiveContainer width="100%" height={240}>
            <BarChart data={modelData} margin={{ top: 4, right: 8, left: 0, bottom: 40 }}>
              <CartesianGrid strokeDasharray="3 3" stroke="#333" />
              <XAxis dataKey="model" tick={{ fill: '#9ca3af', fontSize: 11 }} angle={-30} textAnchor="end" />
              <YAxis tick={{ fill: '#9ca3af', fontSize: 11 }} tickFormatter={(v) => formatTokens(v)} />
              <Tooltip
                contentStyle={{ backgroundColor: '#1e1e2e', border: '1px solid #333', borderRadius: 8, color: '#e2e8f0' }}
                labelStyle={{ color: '#e2e8f0' }}
                itemStyle={{ color: '#e2e8f0' }}
                wrapperStyle={{ outline: 'none' }}
                cursor={{ fill: 'rgba(255,255,255,0.05)' }}
                formatter={(v: number) => formatTokens(v)}
              />
              <Bar dataKey="inputTokens" name="Input" fill="#6366f1" radius={[4, 4, 0, 0]} />
              <Bar dataKey="outputTokens" name="Output" fill="#22d3ee" radius={[4, 4, 0, 0]} />
            </BarChart>
          </ResponsiveContainer>
        </div>

        {/* Token usage timeline — one line per provider */}
        <div className="bg-surface border border-border rounded-xl p-5">
          <h2 className="text-sm font-semibold text-text-muted uppercase tracking-wider mb-4">Usage Timeline (tokens/hour)</h2>
          <ResponsiveContainer width="100%" height={240}>
            <LineChart data={timelineData} margin={{ top: 4, right: 8, left: 0, bottom: 8 }}>
              <CartesianGrid strokeDasharray="3 3" stroke="#333" />
              <XAxis dataKey="hour" tick={{ fill: '#9ca3af', fontSize: 11 }} />
              <YAxis tick={{ fill: '#9ca3af', fontSize: 11 }} tickFormatter={(v) => formatTokens(v)} />
              <Tooltip
                contentStyle={{ backgroundColor: '#1e1e2e', border: '1px solid #333', borderRadius: 8, color: '#e2e8f0' }}
                labelStyle={{ color: '#e2e8f0' }}
                itemStyle={{ color: '#e2e8f0' }}
                wrapperStyle={{ outline: 'none' }}
                formatter={(v: number) => formatTokens(v)}
              />
              <Legend wrapperStyle={{ color: '#9ca3af', fontSize: 12 }} />
              {activeProviders.map(p => (
                <Line
                  key={p}
                  type="monotone"
                  dataKey={PROVIDER_LABELS[p] ?? String(p)}
                  stroke={PROVIDER_COLORS[p] ?? '#6366f1'}
                  strokeWidth={2}
                  dot={false}
                />
              ))}
            </LineChart>
          </ResponsiveContainer>
        </div>
      </div>
    </div>
  );
};

export default AIUsagePage;

