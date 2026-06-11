import React from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { Bot, Boxes, MessageSquare, TerminalSquare, Wrench } from 'lucide-react';
import { gateway, type AgentInfo, type SessionInfo, type ToolInfo } from './api';
import './styles.css';

const queryClient = new QueryClient();
type Page = 'agents' | 'sessions' | 'tools' | 'playground';

function App() {
  const [page, setPage] = React.useState<Page>('playground');
  const nav = [
    { id: 'playground' as const, label: 'Playground', icon: TerminalSquare },
    { id: 'agents' as const, label: 'Agents', icon: Bot },
    { id: 'sessions' as const, label: 'Sessions', icon: MessageSquare },
    { id: 'tools' as const, label: 'Tools', icon: Wrench },
  ];
  return (
    <main className="shell">
      <aside className="rail">
        <div className="mark"><Boxes size={28} /><span>Agent Platform</span></div>
        {nav.map((item) => {
          const Icon = item.icon;
          return <button key={item.id} className={page === item.id ? 'active' : ''} onClick={() => setPage(item.id)}><Icon size={18} />{item.label}</button>;
        })}
      </aside>
      <section className="workspace">
        <header className="hero">
          <p>CONTROL SURFACE</p>
          <h1>Agent 调度与工具调用中枢</h1>
          <span>统一查看 Agent、会话、工具与测试对话流。</span>
        </header>
        {page === 'playground' && <Playground />}
        {page === 'agents' && <Agents />}
        {page === 'sessions' && <Sessions />}
        {page === 'tools' && <Tools />}
      </section>
    </main>
  );
}

function useAsync<T>(loader: () => Promise<T>, deps: React.DependencyList) {
  const [data, setData] = React.useState<T | null>(null);
  const [error, setError] = React.useState<string | null>(null);
  React.useEffect(() => {
    let cancelled = false;
    loader().then((value) => !cancelled && setData(value)).catch((err) => !cancelled && setError(String(err)));
    return () => { cancelled = true; };
  }, deps);
  return { data, error };
}

function Agents() {
  const { data, error } = useAsync<AgentInfo[]>(() => gateway.listAgents(), []);
  return <Panel title="Agent Registry" error={error}>{renderCollection(data, '正在连接 Gateway /api/agents...', 'Gateway 暂未返回已注册 Agent')}{(data ?? []).map((agent) => <article className="card" key={agent.name}><b>{agent.name}</b><p>{agent.description}</p><code>{agent.supportedChannels.join(', ')}</code><span className="badge">P{agent.priority}</span></article>)}</Panel>;
}

function Sessions() {
  const { data, error } = useAsync<SessionInfo[]>(() => gateway.listSessions(), []);
  return <Panel title="Session Timeline" error={error}>{renderCollection(data, '正在加载会话...', '还没有会话记录')}{(data ?? []).map((session) => <article className="card" key={session.id}><b>{session.id}</b><p>{session.userId} via {session.channelId}</p><code>{new Date(session.createdAt).toLocaleString()}</code></article>)}</Panel>;
}

function Tools() {
  const { data, error } = useAsync<ToolInfo[]>(() => gateway.listTools(), []);
  return <Panel title="Tool Bay" error={error}>{renderCollection(data, '正在加载工具...', 'Gateway 暂未返回已注册 Tool')}{(data ?? []).map((tool) => <article className="card tool" key={tool.name}><b>{tool.name}</b><p>{tool.description}</p><details><summary>Input schema</summary><pre>{JSON.stringify(tool.inputSchema, null, 2)}</pre></details></article>)}</Panel>;
}

function Playground() {
  const [content, setContent] = React.useState('请用一句话介绍当前平台能力');
  const [agentName, setAgentName] = React.useState('');
  const [messages, setMessages] = React.useState<{ role: string; content: string }[]>([]);
  const [busy, setBusy] = React.useState(false);
  async function send() {
    setBusy(true);
    const sessionId = 'web_demo';
    setMessages((m) => [...m, { role: 'user', content }]);
    try {
      const response = await gateway.sendMessage({ channelId: 'web', sessionId, userId: 'web-user', content, agentName: agentName || undefined });
      setMessages((m) => [...m, { role: 'assistant', content: response.content }]);
    } catch (err) {
      setMessages((m) => [...m, { role: 'error', content: String(err) }]);
    } finally {
      setBusy(false);
    }
  }
  return <div className="playground"><div className="conversation">{messages.map((m, i) => <div className={`bubble ${m.role}`} key={i}><small>{m.role}</small><span>{m.content}</span></div>)}</div><div className="composer"><input value={agentName} onChange={(e) => setAgentName(e.target.value)} placeholder="Agent name optional" /><textarea value={content} onChange={(e) => setContent(e.target.value)} /><button onClick={send} disabled={busy}>{busy ? 'Running...' : 'Send Message'}</button></div><div className="terminal"><b>Tool calls</b><p>工具调用会通过后端日志与会话流展示；此面板预留为可展开终端输出。</p></div></div>;
}

function Panel({ title, error, children }: React.PropsWithChildren<{ title: string; error: string | null }>) {
  return <section className="panel"><h2>{title}</h2>{error && <div className="error">{error}</div>}<div className="grid">{children}</div></section>;
}

function renderCollection<T>(data: T[] | null, loadingText: string, emptyText: string) {
  if (data === null) return <article className="card muted">{loadingText}</article>;
  if (data.length === 0) return <article className="card muted">{emptyText}</article>;
  return null;
}

createRoot(document.getElementById('root')!).render(<QueryClientProvider client={queryClient}><App /></QueryClientProvider>);
