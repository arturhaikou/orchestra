import React, { useState, useEffect, useCallback } from 'react';
import { useParams, Link } from 'react-router-dom';
import { BarChart, Bar, XAxis, YAxis, Tooltip, ResponsiveContainer, CartesianGrid } from 'recharts';
import {
  Bot, Activity, Ticket as TicketIcon, Code2, Hash, BarChart2,
  BookOpen, Workflow, ArrowRight, Loader2, CheckCircle, XCircle,
  Clock, AlertCircle, FileDiff, TrendingUp, TrendingDown, Layers
} from 'lucide-react';
import { getAgents } from '../../services/agentService';
import { getJobs } from '../../services/jobService';
import { getTickets } from '../../services/ticketService';
import { getAIUsage, getAIUsageSummary } from '../../services/aiUsageService';
import { getSkills } from '../../services/skillService';
import { getWorkflowDefinitions } from '../../services/workflowService';
import { Agent, JobSummary } from '../../types';

const formatTokens = (n: number) =>
  n >= 1_000_000 ? `${(n / 1_000_000).toFixed(1)}M` : n >= 1_000 ? `${(n / 1_000).toFixed(1)}K` : String(n);

const formatRelative = (iso: string) => {
  const diff = Date.now() - new Date(iso).getTime();
  const mins = Math.floor(diff / 60000);
  if (mins < 1) return 'just now';
  if (mins < 60) return `${mins}m ago`;
  const hrs = Math.floor(mins / 60);
  if (hrs < 24) return `${hrs}h ago`;
  return `${Math.floor(hrs / 24)}d ago`;
};

const StatusDot: React.FC<{ status: string }> = ({ status }) => {
  const color =
    status === 'Completed' ? 'bg-emerald-400' :
    status === 'Failed' ? 'bg-red-400' :
    status === 'Running' ? 'bg-indigo-400 animate-pulse' :
    status === 'Cancelled' ? 'bg-zinc-500' : 'bg-amber-400';
  return <span className={`inline-block w-2 h-2 rounded-full ${color}`} />;
};

const StatCard: React.FC<{
  label: string;
  value: string | number;
  sub?: string;
  icon: React.ReactNode;
  color: string;
}> = ({ label, value, sub, icon, color }) => (
  <div className="bg-surface border border-border rounded-xl p-5 flex items-start gap-4">
    <div className={`p-3 rounded-lg bg-surface-alt ${color} shrink-0`}>{icon}</div>
    <div className="min-w-0">
      <div className="text-xs text-text-muted uppercase tracking-wider mb-1">{label}</div>
      <div className="text-2xl font-bold text-text">{value}</div>
      {sub && <div className="text-xs text-text-muted mt-0.5">{sub}</div>}
    </div>
  </div>
);

interface DashboardData {
  agents: Agent[];
  jobs: JobSummary[];
  ticketCount: number;
  aiTotalTokens: number;
  aiApiCalls: number;
  linesAdded: number;
  linesRemoved: number;
  filesModified: number;
  skillCount: number;
  workflowCount: number;
}

const DashboardPage: React.FC = () => {
  const { workspaceId } = useParams<{ workspaceId: string }>();
  const [data, setData] = useState<DashboardData | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const from7d = useCallback(() => {
    const d = new Date();
    d.setDate(d.getDate() - 7);
    return d;
  }, []);

  const load = useCallback(async () => {
    if (!workspaceId) return;
    try {
      const [agents, jobsResult, ticketsResult, aiUsageRecords, aiSummary, skills, workflows] = await Promise.all([
        getAgents(workspaceId),
        getJobs(workspaceId, undefined, 1, 200),
        getTickets(workspaceId, undefined, 100),
        getAIUsage(from7d(), undefined, workspaceId),
        getAIUsageSummary(from7d(), undefined, workspaceId),
        getSkills(workspaceId),
        getWorkflowDefinitions(workspaceId),
      ]);

      const jobs = jobsResult.items;

      let linesAdded = 0;
      let linesRemoved = 0;
      const modifiedFiles = new Set<string>();
      for (const r of aiUsageRecords) {
        linesAdded += r.linesAdded ?? 0;
        linesRemoved += r.linesRemoved ?? 0;
        if (r.filesModified) {
          try {
            const files = JSON.parse(r.filesModified) as string[];
            files.forEach(f => modifiedFiles.add(f));
          } catch {
            modifiedFiles.add(r.filesModified);
          }
        }
      }

      setData({
        agents,
        jobs,
        ticketCount: ticketsResult.totalCount ?? ticketsResult.items?.length ?? 0,
        aiTotalTokens: aiSummary.totalInputTokens + aiSummary.totalOutputTokens,
        aiApiCalls: aiSummary.totalRecords,
        linesAdded,
        linesRemoved,
        filesModified: modifiedFiles.size,
        skillCount: skills.length,
        workflowCount: workflows.length,
      });
    } catch (e) {
      setError('Failed to load dashboard data');
    } finally {
      setIsLoading(false);
    }
  }, [workspaceId, from7d]);

  useEffect(() => {
    load();
    const interval = setInterval(load, 30_000);
    return () => clearInterval(interval);
  }, [load]);

  if (isLoading) {
    return (
      <div className="flex items-center justify-center h-64">
        <Loader2 className="w-8 h-8 animate-spin text-indigo-400" />
      </div>
    );
  }

  if (error || !data) {
    return <div className="text-red-400 p-6">{error ?? 'Unknown error'}</div>;
  }

  const { agents, jobs } = data;

  const busyAgents = agents.filter(a => a.status === 'BUSY').length;

  const today = new Date().toDateString();
  const jobsToday = jobs.filter(j => new Date(j.createdAt).toDateString() === today).length;

  const sevenDaysAgo = from7d().getTime();
  const jobs7d = jobs.filter(j => new Date(j.createdAt).getTime() >= sevenDaysAgo);
  const completedJobs7d = jobs7d.filter(j => j.status === 'Completed').length;
  const failedJobs7d = jobs7d.filter(j => j.status === 'Failed').length;
  const successRate = completedJobs7d + failedJobs7d > 0
    ? Math.round((completedJobs7d / (completedJobs7d + failedJobs7d)) * 100)
    : 100;

  const resolvedByAgents = new Set(
    jobs.filter(j => j.status === 'Completed' && j.ticketId).map(j => j.ticketId!)
  ).size;

  const runningJobs = jobs.filter(j => j.status === 'Running' || j.status === 'Pending').length;

  const jobsByDay = (() => {
    const counts: Record<string, number> = {};
    for (let i = 6; i >= 0; i--) {
      const d = new Date();
      d.setDate(d.getDate() - i);
      counts[d.toLocaleDateString('en-US', { month: 'short', day: 'numeric' })] = 0;
    }
    for (const j of jobs7d) {
      const label = new Date(j.createdAt).toLocaleDateString('en-US', { month: 'short', day: 'numeric' });
      if (label in counts) counts[label]++;
    }
    return Object.entries(counts).map(([day, count]) => ({ day, count }));
  })();

  const recentJobs = [...jobs]
    .sort((a, b) => new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime())
    .slice(0, 20);

  return (
    <div className="p-6 space-y-8">
      <h1 className="text-2xl font-bold text-text">Dashboard</h1>

      {/* Operational row */}
      <section>
        <h2 className="text-xs font-semibold text-text-muted uppercase tracking-wider mb-3">Operations</h2>
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
          <StatCard
            label="Active Agents"
            value={`${busyAgents} / ${agents.length}`}
            sub="BUSY / total"
            icon={<Bot className="w-5 h-5" />}
            color="text-indigo-400"
          />
          <StatCard
            label="Jobs Today"
            value={jobsToday}
            icon={<Activity className="w-5 h-5" />}
            color="text-purple-400"
          />
          <StatCard
            label="Success Rate (7d)"
            value={`${successRate}%`}
            sub={`${completedJobs7d} completed · ${failedJobs7d} failed`}
            icon={<CheckCircle className="w-5 h-5" />}
            color="text-emerald-400"
          />
          <StatCard
            label="Jobs in Progress"
            value={runningJobs}
            icon={<Clock className="w-5 h-5" />}
            color="text-amber-400"
          />
        </div>
      </section>

      {/* Tickets & Code Impact row */}
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-8">
        {/* Tickets */}
        <section>
          <h2 className="text-xs font-semibold text-text-muted uppercase tracking-wider mb-3">Tickets</h2>
          <div className="grid grid-cols-2 gap-4">
            <StatCard
              label="Total Tickets"
              value={data.ticketCount}
              icon={<TicketIcon className="w-5 h-5" />}
              color="text-sky-400"
            />
            <StatCard
              label="Resolved by Agents"
              value={resolvedByAgents}
              sub="unique tickets (7d)"
              icon={<CheckCircle className="w-5 h-5" />}
              color="text-emerald-400"
            />
          </div>
        </section>

        {/* Code Impact */}
        <section>
          <div className="flex items-center gap-2 mb-3">
            <h2 className="text-xs font-semibold text-text-muted uppercase tracking-wider">Code Impact (7d)</h2>
            <span className="text-[10px] text-text-muted bg-surface-alt border border-border rounded px-1.5 py-0.5">CLI agents only</span>
          </div>
          <div className="grid grid-cols-3 gap-4">
            <StatCard
              label="Lines Added"
              value={`+${data.linesAdded.toLocaleString()}`}
              icon={<TrendingUp className="w-5 h-5" />}
              color="text-emerald-400"
            />
            <StatCard
              label="Lines Removed"
              value={`-${data.linesRemoved.toLocaleString()}`}
              icon={<TrendingDown className="w-5 h-5" />}
              color="text-red-400"
            />
            <StatCard
              label="Files Changed"
              value={data.filesModified}
              icon={<FileDiff className="w-5 h-5" />}
              color="text-cyan-400"
            />
          </div>
        </section>
      </div>

      {/* AI Consumption + System Inventory row */}
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-8">
        {/* AI Consumption */}
        <section>
          <div className="flex items-center justify-between mb-3">
            <h2 className="text-xs font-semibold text-text-muted uppercase tracking-wider">AI Consumption (7d)</h2>
            <Link
              to={`/workspaces/${workspaceId}/ai-usage`}
              className="flex items-center gap-1 text-xs text-indigo-400 hover:text-indigo-300 transition-colors"
            >
              View AI Usage <ArrowRight className="w-3 h-3" />
            </Link>
          </div>
          <div className="grid grid-cols-2 gap-4">
            <StatCard
              label="Total Tokens"
              value={formatTokens(data.aiTotalTokens)}
              icon={<Hash className="w-5 h-5" />}
              color="text-indigo-400"
            />
            <StatCard
              label="API Calls"
              value={data.aiApiCalls}
              icon={<BarChart2 className="w-5 h-5" />}
              color="text-purple-400"
            />
          </div>
        </section>

        {/* System Inventory */}
        <section>
          <h2 className="text-xs font-semibold text-text-muted uppercase tracking-wider mb-3">System</h2>
          <div className="grid grid-cols-3 gap-4">
            <StatCard
              label="Agents"
              value={agents.length}
              icon={<Bot className="w-5 h-5" />}
              color="text-indigo-400"
            />
            <StatCard
              label="Skills"
              value={data.skillCount}
              icon={<BookOpen className="w-5 h-5" />}
              color="text-emerald-400"
            />
            <StatCard
              label="Workflows"
              value={data.workflowCount}
              icon={<Layers className="w-5 h-5" />}
              color="text-amber-400"
            />
          </div>
        </section>
      </div>

      {/* Jobs per day chart + System feed */}
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
        {/* Jobs per day */}
        <div className="bg-surface border border-border rounded-xl p-5">
          <h2 className="text-sm font-semibold text-text-muted uppercase tracking-wider mb-4">Jobs per Day (7d)</h2>
          <ResponsiveContainer width="100%" height={200}>
            <BarChart data={jobsByDay} margin={{ top: 4, right: 8, left: 0, bottom: 8 }}>
              <CartesianGrid strokeDasharray="3 3" stroke="#333" />
              <XAxis dataKey="day" tick={{ fill: '#9ca3af', fontSize: 11 }} />
              <YAxis tick={{ fill: '#9ca3af', fontSize: 11 }} allowDecimals={false} />
              <Tooltip
                contentStyle={{ backgroundColor: '#1e1e2e', border: '1px solid #333', borderRadius: 8, color: '#e2e8f0' }}
                labelStyle={{ color: '#e2e8f0' }}
                itemStyle={{ color: '#e2e8f0' }}
                wrapperStyle={{ outline: 'none' }}
                cursor={{ fill: 'rgba(255,255,255,0.05)' }}
              />
              <Bar dataKey="count" name="Jobs" fill="#6366f1" radius={[4, 4, 0, 0]} />
            </BarChart>
          </ResponsiveContainer>
        </div>

        {/* System feed */}
        <div className="bg-surface border border-border rounded-xl overflow-hidden">
          <div className="px-5 py-4 border-b border-border flex items-center justify-between">
            <h2 className="text-sm font-semibold text-text-muted uppercase tracking-wider">Recent Jobs</h2>
            <Link to={`/workspaces/${workspaceId}/jobs`} className="text-xs text-indigo-400 hover:text-indigo-300 transition-colors flex items-center gap-1">
              All jobs <ArrowRight className="w-3 h-3" />
            </Link>
          </div>
          <div className="divide-y divide-border max-h-[240px] overflow-y-auto">
            {recentJobs.length === 0 && (
              <div className="px-5 py-8 text-center text-text-muted text-sm">No jobs yet.</div>
            )}
            {recentJobs.map(j => (
              <Link
                key={j.id}
                to={`/workspaces/${workspaceId}/jobs/${j.id}`}
                className="flex items-center gap-3 px-5 py-3 hover:bg-surface-alt transition-colors"
              >
                <StatusDot status={j.status} />
                <div className="flex-1 min-w-0">
                  <div className="text-sm text-text truncate">{j.agentName ?? 'Agent'}</div>
                  {j.ticketId && (
                    <div className="text-xs text-text-muted truncate">Ticket #{j.ticketId.slice(0, 8)}</div>
                  )}
                </div>
                <span className="text-xs text-text-muted shrink-0">{formatRelative(j.createdAt)}</span>
              </Link>
            ))}
          </div>
        </div>
      </div>
    </div>
  );
};

export default DashboardPage;
