import { afterEach, describe, expect, it } from 'vitest';
import { ApiError } from '@/lib/errors';
import { lifecycleActionKey, restartRequiredForCode, toTaskError } from '@/lib/tasks/task-feedback';
import { cancelTask } from '@/lib/tasks/use-task-actions';
import { useTasks, type TaskRecord } from '@/stores/tasks';

function sampleTask(overrides: Partial<TaskRecord> = {}): TaskRecord {
  return {
    id: 'task-1',
    kind: 'enable',
    targetId: 'demo',
    targetLabel: 'Demo',
    status: 'running',
    stage: 'stage.enable',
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
    ...overrides,
  };
}

describe('任务反馈口径', () => {
  afterEach(() => {
    useTasks.setState({ tasks: [] });
  });

  it('生命周期动作名按四类动作映射', () => {
    expect(lifecycleActionKey('enable')).toBe('kindEnable');
    expect(lifecycleActionKey('uninstall')).toBe('kindUninstall');
  });

  it('失败任务产出主文案键与下一步键，隔离态错误指向重启宿主', () => {
    const error = new ApiError({ status: 400, code: 'plugin.activation_quarantined', message: 'quarantined' });
    const taskError = toTaskError(error);

    expect(taskError.status).toBe(400);
    expect(taskError.code).toBe('plugin.activation_quarantined');
    expect(taskError.messageKey).toBe('errors.activationQuarantined.message');
    expect(taskError.nextStepKey).toBe('errors.activationQuarantined.next');
    expect(restartRequiredForCode(taskError.code)).toBe(true);
    expect(restartRequiredForCode('plugin.activation_failed')).toBe(false);
  });

  it('未知抛出值也有可展示的主文案与下一步', () => {
    const taskError = toTaskError('boom');
    expect(taskError.messageKey).toBe('errors.unknown.message');
    expect(taskError.nextStepKey).toBe('errors.unknown.next');
  });

  it('没有 AbortController 时取消不制造“取消中”死状态', () => {
    useTasks.setState({ tasks: [sampleTask()] });

    cancelTask('task-1');

    const task = useTasks.getState().tasks[0];
    expect(task?.status).toBe('running');
    expect(task?.stage).toBe('stage.enable');
    expect(task?.canCancel).toBe(false);
  });

  it('上传任务在控制器缺失时同样不会伪造取消进度', () => {
    useTasks.setState({
      tasks: [sampleTask({ kind: 'install', canCancel: true, file: new File(['x'], 'demo.fpkg') })],
    });
    cancelTask('task-1');
    expect(useTasks.getState().tasks[0]?.status).toBe('running');
    expect(useTasks.getState().tasks[0]?.stage).toBe('stage.enable');
  });
});
