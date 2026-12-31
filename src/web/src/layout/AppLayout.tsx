import { lazy, Suspense, useEffect, useState } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import { Button, Layout, Spin, type MenuProps } from 'antd';
import { BarChartOutlined } from '@ant-design/icons';
import { homePath, isEnabled, type PagePath } from '../routes/menu';
import { closePage, readLayout, saveLayout } from './layoutState';
import Sidebar from './Sidebar';
import Navbar from './Navbar';
import TagsBar from './TagsBar';
const StatisticsPage = lazy(() => import('../pages/statistics/StatisticsPage'));
const ResearchPage = lazy(() => import('../pages/research/ResearchPage'));

export default function AppLayout() {
  const location = useLocation();
  const navigate = useNavigate();
  const [state, setState] = useState(readLayout);
  const [refreshKeys, setRefreshKeys] = useState<Record<string, number>>({});
  const [narrow, setNarrow] = useState(() => window.matchMedia('(max-width: 760px)').matches);
  useEffect(() => {
    const media = window.matchMedia('(max-width: 760px)');
    const update = () => setNarrow(media.matches);
    media.addEventListener('change', update);
    return () => media.removeEventListener('change', update);
  }, []);
  const collapsed = narrow || state.collapsed;
  const path = location.pathname === '/' ? state.lastPath :
    isEnabled(location.pathname) ? location.pathname : homePath;
  const active: PagePath = path;

  useEffect(() => {
    if (location.pathname === '/' || !isEnabled(location.pathname)) {
      navigate(active, { replace: true });
    }
    setState(previous => ({
      ...previous, lastPath: active,
      opened: previous.opened.includes(active) ? previous.opened : [...previous.opened, active],
    }));
  }, [location.pathname, active, navigate]);
  useEffect(() => { saveLayout(state); }, [state]);

  const open = (key: string) => { if (isEnabled(key)) navigate(key); };
  const close = (key: PagePath) => {
    const next = closePage(state.opened, key, active);
    setState(s => ({ ...s, opened: next.opened, lastPath: next.active }));
    if (key === active && key !== homePath) navigate(next.active);
  };
  const refresh = (key: PagePath) => {
    setRefreshKeys(previous => ({ ...previous, [key]: (previous[key] ?? 0) + 1 }));
    if (key !== active) navigate(key);
  };
  const group = (key: PagePath, all: boolean) => {
    const opened = state.opened.filter(p => p === homePath || (!all && p === key));
    const next = opened.includes(key) ? key : homePath;
    setState(s => ({ ...s, opened, lastPath: next }));
    if (active !== next) navigate(next);
  };
  const actions = (key: PagePath): MenuProps['items'] => [
    { key: 'refresh', label: '刷新此页', onClick: () => refresh(key) },
    { key: 'close', label: '关闭此页', disabled: key === homePath, onClick: () => close(key) },
    { key: 'others', label: '关闭其他页签', onClick: () => group(key, false) },
    { key: 'all', label: '关闭全部页签', onClick: () => group(key, true) },
  ];
  const statisticsOpen = state.opened.includes('/statistics') || active === '/statistics';

  return <Layout className="app-shell">
    <Sidebar collapsed={collapsed} active={active} onOpen={open} />
    <Layout className="workspace">
      <Navbar active={active} collapsed={collapsed} narrow={narrow}
        onToggle={() => setState(s => ({ ...s, collapsed: !s.collapsed }))} />
      <TagsBar opened={state.opened} active={active} onOpen={open} onClose={close} actions={actions} />
      <main className="page-content">
        {active === '/overview' && <section className="overview-panel" key={'overview-' + (refreshKeys['/overview'] ?? 0)}>
          <h1>市场概览</h1><p>投资分析工作台</p>
          <Button type="primary" icon={<BarChartOutlined />} onClick={() => open('/statistics')}>打开统计数据</Button>
        </section>}
        {statisticsOpen && <div hidden={active !== '/statistics'}>
          <Suspense fallback={<Spin />}>
            <StatisticsPage key={'statistics-' + (refreshKeys['/statistics'] ?? 0)} active={active === '/statistics'} />
          </Suspense>
        </div>}
        {state.opened.filter(p => p !== '/statistics' && p !== '/overview').map(p =>
          <div key={p + '-' + (refreshKeys[p] ?? 0)} hidden={active !== p}>
            <Suspense fallback={<Spin />}><ResearchPage path={p} onOpen={open} /></Suspense>
          </div>)}
      </main>
    </Layout>
  </Layout>;
}
