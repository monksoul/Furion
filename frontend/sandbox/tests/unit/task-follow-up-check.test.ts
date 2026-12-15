import { beforeEach, describe, expect, it, vi } from 'vitest';

const reconcileOpenTasks = vi.hoisted(() => vi.fn());
const refreshPluginSurfaces = vi.hoisted(() => vi.fn());
const refreshAttentionSurfaces = vi.hoisted(() => vi.fn());
const mutate = vi.hoisted(() => vi.fn());

vi.mock('@/features/tasks/task-reconciliation', () => ({ reconcileOpenTasks }));
vi.mock('@/lib/api/invalidation', () => ({ refreshPluginSurfaces, refreshAttentionSurfaces }));
vi.mock('swr', () => ({ mutate }));

import { checkTaskFollowUpNow } from '@/features/tasks/task-follow-up';

describe('任务后台确认数据刷新', () => {
  beforeEach(() => {
    reconcileOpenTasks.mockReset();
    refreshPluginSurfaces.mockReset();
    refreshAttentionSurfaces.mockReset();
    mutate.mockReset();
  });

  it('回执有变化时定向刷新插件与待处理数据', async () => {
    reconcileOpenTasks.mockResolvedValue({ checked: 1, updated: 1, completed: 1 });

    await checkTaskFollowUpNow();

    expect(refreshPluginSurfaces).toHaveBeenCalledTimes(1);
    expect(refreshAttentionSurfaces).toHaveBeenCalledTimes(1);
    expect(mutate).toHaveBeenCalledWith('/frontend');
  });

  it('回执无变化时不触发页面数据刷新', async () => {
    reconcileOpenTasks.mockResolvedValue({ checked: 1, updated: 0, completed: 0 });

    await checkTaskFollowUpNow();

    expect(refreshPluginSurfaces).not.toHaveBeenCalled();
    expect(refreshAttentionSurfaces).not.toHaveBeenCalled();
    expect(mutate).not.toHaveBeenCalled();
  });
});
