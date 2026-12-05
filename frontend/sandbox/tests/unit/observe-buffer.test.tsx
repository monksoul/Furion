import { act, renderHook, screen } from '@testing-library/react';
import { List } from '@astryxdesign/core/List';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { PagedBufferView } from '@/components/common/buffer/PagedBufferView';
import { EventFeedRow, EventPluginCell } from '@/components/common/buffer/EventRow';
import { useBufferPaging } from '@/components/common/buffer/use-buffer-paging';
import { LogsTable } from '@/components/observe/LogsTable';
import type { EventRow, LogRow } from '@/lib/api/schemas';
import { renderWithIntl } from '../support/render';

function bufferStatus(overrides: Partial<Parameters<typeof PagedBufferView>[0]['status']> = {}) {
  return {
    isLoading: false,
    isValidating: false,
    error: undefined,
    hasData: true,
    isEmpty: false,
    onRetry: () => {},
    ...overrides,
  };
}

const REFRESH = { label: zhCN.common.refresh, isRefreshing: false, onRefresh: () => {} };

const EVENT: EventRow = {
  timestampUtc: '2026-01-02T03:04:05Z',
  pluginId: 'furion',
  targetPluginId: 'demo',
  eventType: 'Demo.Plugin.Unloaded',
  level: 'information',
  message: '生命周期事件',
  data: null,
};

const LOG: LogRow = {
  timestampUtc: '2026-01-02T03:04:05Z',
  level: 'warning',
  category: 'Demo.Category',
  message: '示例日志',
  exception: null,
};

describe('分页缓冲骨架', () => {
  it('首屏加载显示骨架并隐藏正文', () => {
    renderWithIntl(
      <PagedBufferView
        title="事件"
        filters={null}
        refresh={REFRESH}
        status={bufferStatus({ isLoading: true, hasData: false })}
        empty={null}
      >
        <span>正文</span>
      </PagedBufferView>,
    );

    expect(screen.getByText(zhCN.common.loading)).toBeInTheDocument();
    expect(screen.queryByText('正文')).toBeNull();
  });

  it('错误态显示重试按钮且不显示正文', () => {
    const onRetry = vi.fn();
    renderWithIntl(
      <PagedBufferView
        title="事件"
        filters={null}
        refresh={REFRESH}
        status={bufferStatus({ error: new Error('boom'), hasData: false, onRetry })}
        empty={null}
      >
        <span>正文</span>
      </PagedBufferView>,
    );

    expect(screen.getByRole('alert')).toBeInTheDocument();
    screen.getByRole('button', { name: zhCN.common.retry }).click();
    expect(onRetry).toHaveBeenCalledTimes(1);
    expect(screen.queryByText('正文')).toBeNull();
  });

  it('空态与正文互斥', () => {
    renderWithIntl(
      <PagedBufferView
        title="事件"
        filters={null}
        refresh={REFRESH}
        status={bufferStatus({ isEmpty: true })}
        empty={<span>没有记录</span>}
      >
        <span>正文</span>
      </PagedBufferView>,
    );

    expect(screen.getByText('没有记录')).toBeInTheDocument();
    expect(screen.queryByText('正文')).toBeNull();
  });

  it('有数据时渲染正文', () => {
    renderWithIntl(
      <PagedBufferView
        title="事件"
        filters={null}
        refresh={REFRESH}
        status={bufferStatus()}
        empty={<span>没有记录</span>}
      >
        <span>正文</span>
      </PagedBufferView>,
    );

    expect(screen.getByText('正文')).toBeInTheDocument();
    expect(screen.queryByText('没有记录')).toBeNull();
  });
});

describe('服务端分页', () => {
  it('响应未到时回退请求页与固定页长', () => {
    const { result } = renderHook(() => useBufferPaging(undefined, 2, zhCN.common.pagination));
    expect(result.current.currentPage).toBe(2);
    expect(result.current.pageSize).toBe(20);
    expect(result.current.total).toBe(0);
    expect(result.current.showPagination).toBe(false);
  });

  it('页码与总数取后端响应，超过一页才显示分页', () => {
    const { result } = renderHook(() =>
      useBufferPaging({ page: 3, pageSize: 20, total: 41 }, 1, zhCN.common.pagination),
    );
    expect(result.current.currentPage).toBe(3);
    expect(result.current.total).toBe(41);
    expect(result.current.showPagination).toBe(true);
  });

  it('翻页写入 query，回到第一页时移除页码', () => {
    window.history.replaceState({}, '', '/zh-CN/observe/');
    const { result } = renderHook(() => useBufferPaging(undefined, 1, zhCN.common.pagination));
    act(() => result.current.goToPage(3));
    expect(window.location.search).toContain('page=3');
    act(() => result.current.goToPage(1));
    expect(window.location.search).not.toContain('page=');
  });
});

describe('共享事件行', () => {
  it('插件列以目标为主、发布者作次要说明，大脑标识显示为宿主', () => {
    renderWithIntl(
      <EventPluginCell
        publisherId="furion"
        targetId="demo"
        hostLabel={zhCN.common.hostScope}
        publisherLabel={zhCN.observe.eventPublisher}
      />,
    );

    expect(screen.getByText('demo')).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.eventPublisher + ': ' + zhCN.common.hostScope)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.observe.eventPublisher + ': furion')).toBeNull();
  });

  it('主标识与发布者相同时不重复显示', () => {
    renderWithIntl(
      <EventPluginCell
        publisherId="demo"
        targetId="demo"
        hostLabel={zhCN.common.hostScope}
        publisherLabel={zhCN.observe.eventPublisher}
      />,
    );

    expect(screen.getByText('demo')).toBeInTheDocument();
    expect(screen.queryByText(zhCN.observe.eventPublisher + ': demo')).toBeNull();
  });

  it('最近活动行按目标 ← 发布者拼装说明', () => {
    renderWithIntl(
      <List>
        <EventFeedRow event={EVENT} locale="zh-CN" hostLabel={zhCN.common.hostScope} />
      </List>,
    );

    expect(screen.getByText('生命周期事件')).toBeInTheDocument();
    expect(screen.getByText('Demo.Plugin.Unloaded · demo ← ' + zhCN.common.hostScope)).toBeInTheDocument();
  });

  it('没有插件标识时回退宿主范围文案', () => {
    renderWithIntl(
      <List>
        <EventFeedRow
          event={{ ...EVENT, pluginId: null, targetPluginId: null }}
          locale="zh-CN"
          hostLabel={zhCN.common.hostScope}
        />
      </List>,
    );

    expect(screen.getByText('Demo.Plugin.Unloaded · ' + zhCN.common.hostScope)).toBeInTheDocument();
  });
});

describe('日志表格', () => {
  it('桌面表格渲染当前页并打开详情', () => {
    const onSelect = vi.fn();
    function Harness() {
      const paging = useBufferPaging({ page: 1, pageSize: 20, total: 1 }, 1, zhCN.common.pagination);
      return <LogsTable items={[LOG]} paging={paging} locale="zh-CN" onSelect={onSelect} />;
    }
    renderWithIntl(<Harness />);

    expect(screen.getByRole('table')).toBeInTheDocument();
    expect(screen.getByText('示例日志')).toBeInTheDocument();
    expect(screen.getByText('Demo.Category')).toBeInTheDocument();
    screen.getByRole('button', { name: zhCN.common.details }).click();
    expect(onSelect).toHaveBeenCalledWith(LOG);
  });
});

describe('日志表格页码回退', () => {
  beforeEach(() => {
    window.history.replaceState({}, '', '/zh-CN/observe/');
  });

  it('请求页与响应页不一致时以响应页为准', () => {
    const { result } = renderHook(() =>
      useBufferPaging({ page: 4, pageSize: 20, total: 61 }, 2, zhCN.common.pagination),
    );
    expect(result.current.currentPage).toBe(4);
  });
});
