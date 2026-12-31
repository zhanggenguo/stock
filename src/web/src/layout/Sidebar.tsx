import { useEffect, useState } from 'react';
import { Layout, Menu, type MenuProps } from 'antd';
import {
  ApartmentOutlined, BankOutlined, BarChartOutlined, FundOutlined,
  HomeOutlined, LineChartOutlined, ShopOutlined,
} from '@ant-design/icons';
import { categoryFor, dataCategories, menuPathFor, type PagePath } from '../routes/menu';

const icons = {
  macro: <FundOutlined />, money: <BankOutlined />, property: <HomeOutlined />,
  industry: <ApartmentOutlined />, securities: <ShopOutlined />,
};

export default function Sidebar({ collapsed, active, onOpen }: {
  collapsed: boolean; active: PagePath; onOpen: (key: string) => void;
}) {
  const activeCategory = categoryFor(active)?.key;
  const [openKeys, setOpenKeys] = useState<string[]>(() => [activeCategory ?? 'securities']);
  useEffect(() => {
    if (activeCategory) setOpenKeys(keys => keys.includes(activeCategory) ? keys : [...keys, activeCategory]);
  }, [activeCategory]);
  const items: MenuProps['items'] = dataCategories.map(category => ({
    key: category.key, icon: icons[category.key], label: category.title,
    children: category.children.map(child => 'path' in child
      ? { key: child.path, label: child.title, icon: <BarChartOutlined /> }
      : { key: child.key, label: <span className="pending-menu-label">{child.title}<small>待接入</small></span>, disabled: true }),
  }));
  return <Layout.Sider className="app-sidebar" width={216} collapsedWidth={56} collapsed={collapsed} trigger={null}>
    <div className="brand"><span className="brand-icon"><LineChartOutlined /></span>
      {!collapsed && <span>投资分析</span>}</div>
    {!collapsed && <div className="menu-caption">工作空间</div>}
    <Menu theme="dark" mode="inline" inlineCollapsed={collapsed} selectedKeys={[menuPathFor(active)]}
      openKeys={collapsed ? undefined : openKeys} onOpenChange={keys => { if (!collapsed) setOpenKeys(keys); }}
      items={items} onClick={({ key }) => onOpen(key)} />
  </Layout.Sider>;
}
