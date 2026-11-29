import '@testing-library/jest-dom/vitest';
import { cleanup, configure } from '@testing-library/react';
import { afterEach } from 'vitest';

// 每个用例结束清理 DOM，避免跨用例残留的挂载组件影响断言。
afterEach(() => {
  cleanup();
});

// 并行跑满 CPU 时，覆盖层挂载与取数回读可能超过默认 1 秒；放宽异步断言等待，不改变断言内容。
configure({ asyncUtilTimeout: 5000 });

/**
 * jsdom 31 只声明 HTMLDialogElement，不实现 showModal/close。
 *
 * Astryx 的 Dialog/Drawer/AlertDialog 都基于原生 <dialog>，组件测试需要这两个方法
 * 才能挂载；这里给出只维护 open 属性的最小实现，不改变受测组件的逻辑。
 */
if (typeof HTMLDialogElement !== 'undefined') {
  const prototype = HTMLDialogElement.prototype;
  if (typeof prototype.showModal !== 'function') {
    prototype.showModal = function showModal(this: HTMLDialogElement): void {
      this.setAttribute('open', '');
    };
  }
  if (typeof prototype.close !== 'function') {
    prototype.close = function close(this: HTMLDialogElement): void {
      this.removeAttribute('open');
    };
  }
}
