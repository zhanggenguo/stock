import React from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter } from 'react-router-dom';
import { ConfigProvider } from 'antd';
import zhCN from 'antd/locale/zh_CN';
import AppLayout from './layout/AppLayout';
import './styles.css';

createRoot(document.getElementById('root')!).render(
  <React.StrictMode>
    <ConfigProvider locale={zhCN} theme={{ token: { colorPrimary: '#1677ed', borderRadius: 6, controlHeight: 28, fontSize: 13, fontFamily: '"Microsoft YaHei", "PingFang SC", sans-serif' } }}>
      <BrowserRouter><AppLayout /></BrowserRouter>
    </ConfigProvider>
  </React.StrictMode>,
);
