import { Button } from 'antd';
import { MenuFoldOutlined, MenuUnfoldOutlined } from '@ant-design/icons';
import { categoryFor, pageFor, type PagePath } from '../routes/menu';

export default function Navbar({ active, collapsed, narrow, onToggle }: {
  active: PagePath; collapsed: boolean; narrow: boolean; onToggle: () => void;
}) {
  return <header className="navbar">
    <Button type="text" aria-label="切换侧栏" disabled={narrow} icon={collapsed ? <MenuUnfoldOutlined /> : <MenuFoldOutlined />}
      onClick={onToggle} />
    <div className="breadcrumbs"><span>{categoryFor(active)?.title ?? '工作空间'}</span><span>›</span><strong>{pageFor(active)?.title}</strong></div>
    <div className="workspace-label">研究工作台</div>
  </header>;
}
