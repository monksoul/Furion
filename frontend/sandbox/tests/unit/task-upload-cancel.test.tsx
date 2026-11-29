import { act, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { cancelTask } from '@/lib/tasks/use-task-actions';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { applyTestTokens, resetConsoleSession } from '../support/render';
import { renderTaskActions } from './task-actions-harness';

/** 上传任务的标签，用于在任务队列里定位它。 */
const PACKAGE_LABEL = 'demo.fpkg';

/** 取当前上传任务。 */
function uploadTask() {
  return useTasks.getState().tasks.find((candidate) => candidate.targetLabel === PACKAGE_LABEL);
}

describe('上传任务取消', () => {
  beforeEach(() => {
    applyTestTokens();
    useTasks.setState({ tasks: [] });
    useUi.setState({ attentionOpen: false, taskTrayOpen: false });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    useTasks.setState({ tasks: [] });
  });

  it('取消上传只回到已取消，不伪造校验或完成进度', async () => {
    let aborted = false;
    const requested: string[] = [];
    vi.stubGlobal(
      'fetch',
      vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
        requested.push(String(input));
        const signal = init?.signal ?? null;
        return new Promise<Response>((_resolve, reject) => {
          const stop = (): void => {
            aborted = true;
            reject(new DOMException('Aborted', 'AbortError'));
          };
          if (signal?.aborted === true) {
            stop();
            return;
          }
          signal?.addEventListener('abort', stop, { once: true });
        });
      })
    );
    const stages: string[] = [];
    const unsubscribe = useTasks.subscribe((state) => {
      const task = state.tasks.find((candidate) => candidate.targetLabel === PACKAGE_LABEL);
      if (task !== undefined) stages.push(task.stage);
    });
    const { result } = renderTaskActions();

    let taskId = '';
    try {
      act(() => {
        taskId = result.current.startPackage('install', new File(['x'], PACKAGE_LABEL), {}, PACKAGE_LABEL, null);
      });
      await waitFor(() => expect(requested).toHaveLength(1));
      await waitFor(() => expect(uploadTask()?.stage).toBe('stage.uploading'));

      act(() => {
        cancelTask(taskId);
      });
      await waitFor(() => expect(uploadTask()?.status).toBe('canceled'));

      const task = uploadTask();
      expect(task?.id).toBe(taskId);
      expect(task?.stage).toBe('stage.canceled');
      expect(task?.receipt).toBeNull();
      expect(task?.error).toBeNull();
      expect(task?.canCancel).toBe(false);
      expect(task?.finishedAt).not.toBeNull();
      expect(aborted).toBe(true);
      expect(stages).toContain('stage.uploading');
      expect(stages).toContain('stage.canceling');
      expect(stages).not.toContain('stage.verifying');
      expect(stages).not.toContain('stage.completed');
    } finally {
      unsubscribe();
    }
  });
});
