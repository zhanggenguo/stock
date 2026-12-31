import { Button, Dropdown, type MenuProps } from 'antd';
import { CloseOutlined, MoreOutlined } from '@ant-design/icons';
import { homePath, pageFor, type PagePath } from '../routes/menu';

export default function TagsBar({ opened, active, onOpen, onClose, actions }: {
  opened: PagePath[]; active: PagePath; onOpen: (key: string) => void;
  onClose: (key: PagePath) => void; actions: (key: PagePath) => MenuProps['items'];
}) {
  return <div className="tags-bar">
    <div className="tags-scroll" role="tablist" aria-label="已打开页面">
      {opened.map(key => <Dropdown key={key} trigger={['contextMenu']} menu={{ items: actions(key) }}>
        <div className={'page-tag' + (active === key ? ' selected' : '')}>
          <button role="tab" aria-selected={active === key} onClick={() => onOpen(key)}>{pageFor(key)?.title}</button>
          {key !== homePath && <button className="close-tag" aria-label={'关闭' + pageFor(key)?.title}
            onClick={() => onClose(key)}><CloseOutlined /></button>}
        </div>
      </Dropdown>)}
    </div>
    <Dropdown trigger={['click']} menu={{ items: actions(active) }}>
      <Button type="text" icon={<MoreOutlined />} aria-label="页签操作" />
    </Dropdown>
  </div>;
}
