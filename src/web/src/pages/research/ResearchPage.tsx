import { lazy, Suspense } from 'react';
import { Alert, Button, Spin } from 'antd';
import type { PagePath } from '../../routes/menu';
import type { OpenPage } from './api';

const CompanyPages = lazy(() => import('./CompanyPages'));
const HolderPages = lazy(() => import('./HolderPages'));
const FundPages = lazy(() => import('./FundPages'));

export function QueryStatus({ loading, error, retry }: { loading: boolean; error?: string; retry: () => void }) {
  if (loading) return <div className="research-loading"><Spin /></div>;
  if (error) return <Alert type="error" showIcon message={error} action={<Button onClick={retry}>重试</Button>} />;
  return null;
}

export default function ResearchPage({ path, onOpen }: { path: PagePath; onOpen: OpenPage }) {
  return <section className="research-page"><Suspense fallback={<Spin />}>
    {path.startsWith('/companies') || path === '/industries'
      ? <CompanyPages path={path} onOpen={onOpen} />
      : path.startsWith('/holders') ? <HolderPages path={path} onOpen={onOpen} />
      : <FundPages path={path} onOpen={onOpen} />}
  </Suspense></section>;
}
