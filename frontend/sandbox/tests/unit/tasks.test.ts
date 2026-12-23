import { describe, expect, it } from 'vitest';
import { activeTaskCount, isActiveStatus, isOpenStatus, newTaskId, type TaskRecord } from '@/stores/tasks';

function task(id: string, status: TaskRecord['status']): TaskRecord {
  return {
    id,
    kind: 'install',
    targetId: null,
    targetLabel: 'demo',
    status,
    stage: 'task.stage.queued',
    startedAt: 0,
    finishedAt: null,
    error: null,
    trust: null,
    identity: null,
    resultPlugins: [],
    resultState: null,
    receipt: null,
    versionBefore: null,
    options: {},
    file: null,
    canCancel: false,
  };
}

describe('任务统计', () => {
  it('只统计仍需关注的任务', () => {
    expect(
      activeTaskCount([
        task('1', 'running'),
        task('2', 'success'),
        task('3', 'needs-trust'),
        task('4', 'error'),
        task('5', 'waiting'),
      ]),
    ).toBe(3);
  });

  it('等待用户确认的任务不算进行中，但仍需继续关注', () => {
    for (const status of ['needs-trust', 'needs-identity'] as const) {
      expect(isActiveStatus(status)).toBe(false);
      expect(isOpenStatus(status)).toBe(true);
    }
    for (const status of ['queued', 'running', 'waiting'] as const) {
      expect(isActiveStatus(status)).toBe(true);
    }
  });

  it('生成非空且不同的任务标识', () => {
    const first = newTaskId();
    const second = newTaskId();
    expect(first.length).toBeGreaterThan(0);
    expect(first).not.toBe(second);
  });
});
