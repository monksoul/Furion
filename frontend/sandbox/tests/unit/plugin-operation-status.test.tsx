import { screen, within } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { PluginOperationStatus } from '@/components/plugins/PluginOperationStatus';
import { buildTaskRecord } from '@/features/tasks/task-updates';
import { useTasks } from '@/stores/tasks';
import { renderWithIntl } from '../support/render';

describe('插件后台确认条', () => {
  afterEach(() => {
    useTasks.setState({ tasks: [] });
  });

  it('待确认任务显示确认条和立即检查入口', async () => {
    const task = {
      ...buildTaskRecord({
        kind: 'reload',
        targetId: 'demo',
        targetLabel: 'Demo',
        status: 'accepted',
        stage: 'stage.accepted',
      }),
      followUpUntil: Date.now() + 25_000,
      receipt: {
        outcome: 'accepted' as const,
        messageKey: 'task.receipt.reloadUnconfirmed',
        caveatKey: null,
        nextStepKey: null,
        reason: null,
        targetVersion: null,
        detail: null,
      },
    };
    useTasks.setState({ tasks: [task] });

    const view = renderWithIntl(<PluginOperationStatus pluginId="demo" />);

    expect(await within(view.container).findByText(zhCN.plugins.followUpTitle)).toBeInTheDocument();
    expect(within(view.container).getByRole('button', { name: zhCN.plugins.followUpRefresh })).toBeInTheDocument();
  });

  it('没有待确认任务时不显示确认条', () => {
    const view = renderWithIntl(<PluginOperationStatus pluginId="demo" />);

    expect(within(view.container).queryByText(zhCN.plugins.followUpTitle)).toBeNull();
    expect(screen.queryByRole('button', { name: zhCN.plugins.followUpRefresh })).toBeNull();
  });
});
