import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { Text } from '@astryxdesign/core/Text';
import { HealthChecks } from '@/components/common/health/HealthChecks';
import { ApiError } from '@/lib/errors';
import { renderWithIntl } from '../support/render';

/** 覆盖健康、降级与内核检查的固定检查项。 */
const CHECKS = [
  { name: 'database', status: 'degraded', description: 'slow query', durationMs: 12.5, kernel: false },
  { name: 'self', status: 'healthy', description: null, durationMs: 0.4, kernel: true }
];

describe('健康检查渲染', () => {
  it('列表变体展示整体状态、检查项、来源标记与耗时', () => {
    renderWithIntl(
      <HealthChecks
        variant="list"
        status="degraded"
        checks={CHECKS}
        locale="zh-CN"
        empty={<Text>没有检查项</Text>}
        meta={<Text>总耗时 13.0 ms</Text>}
        sourceLabels={{ kernel: '大脑检查', plugin: '插件检查' }}
      />
    );

    expect(screen.getByText('总耗时 13.0 ms')).toBeInTheDocument();
    expect(screen.getAllByText('降级')).toHaveLength(2);
    expect(screen.getByText('健康')).toBeInTheDocument();
    expect(screen.getByText('database')).toBeInTheDocument();
    expect(screen.getByText('slow query')).toBeInTheDocument();
    expect(screen.getByText('12.5 ms')).toBeInTheDocument();
    expect(screen.getByText('大脑检查')).toBeInTheDocument();
    expect(screen.getByText('插件检查')).toBeInTheDocument();
    expect(screen.queryByText('没有检查项')).not.toBeInTheDocument();
  });

  it('没有检查项时给出空态，整体状态仍然可见', () => {
    renderWithIntl(
      <HealthChecks
        variant="list"
        status="healthy"
        checks={[]}
        locale="zh-CN"
        empty={<Text>没有检查项</Text>}
      />
    );

    expect(screen.getByText('没有检查项')).toBeInTheDocument();
    expect(screen.getByText('健康')).toBeInTheDocument();
  });

  it('请求失败时展示可重试错误态', async () => {
    const onRetry = vi.fn();
    renderWithIntl(
      <HealthChecks
        variant="list"
        checks={[]}
        locale="zh-CN"
        empty={<Text>没有检查项</Text>}
        error={new ApiError({ status: 500, message: 'server error' })}
        onRetry={onRetry}
      />
    );

    expect(await screen.findByText('宿主处理请求时出错。')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: '重试' }));
    expect(onRetry).toHaveBeenCalledTimes(1);
  });

  it('表格变体展示整体状态与检查项四列', async () => {
    renderWithIntl(
      <HealthChecks
        variant="table"
        status="unhealthy"
        statusLabel="状态"
        checks={CHECKS}
        locale="zh-CN"
        empty={<Text>没有检查项</Text>}
        columnLabels={{ name: '检查项', status: '状态', description: '说明', duration: '耗时' }}
      />
    );

    expect(await screen.findByRole('columnheader', { name: '检查项' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: '状态' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: '说明' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: '耗时' })).toBeInTheDocument();

    const databaseRow = screen.getByRole('row', { name: /database/ });
    expect(within(databaseRow).getByText('降级')).toBeInTheDocument();
    expect(within(databaseRow).getByText('slow query')).toBeInTheDocument();
    expect(within(databaseRow).getByText('12.5 ms')).toBeInTheDocument();

    // 说明为空的检查项显示统一占位符，不渲染 null。
    const selfRow = screen.getByRole('row', { name: /self/ });
    expect(within(selfRow).getByText('无')).toBeInTheDocument();
    expect(screen.queryByText('null')).not.toBeInTheDocument();
  });
});
