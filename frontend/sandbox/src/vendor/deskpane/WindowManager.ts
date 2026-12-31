// ============================================================
// DeskPane — WindowManager
// 核心大腦：管理所有視窗的生命週期與狀態
// ============================================================

import { WindowConfig, WindowState } from './types';
import { EventBus } from './EventBus';
import { DragResizeHandler, DragResizeOptions } from './DragResizeHandler';
import {
  createWindowDOM,
  DEFAULT_WINDOW_LABELS,
  applyGeometry,
  createModalOverlay,
  renderTitleIcon,
  WindowElements,
  type WindowLabels,
} from './DOMRenderer';
import { snapPosition, snapResize, SnapRect, SnapGuide } from './SnapHelper';

/** WindowManager 事件清單 */
export type WinEvent =
  | 'window:opened'
  | 'window:closed'
  | 'window:focused'
  | 'window:minimized'
  | 'window:maximized'
  | 'window:restored'
  | 'window:maximized-drag-restored'
  | 'window:drag-start'
  | 'window:drag-end'
  | 'window:resize-start'
  | 'window:resize-end'
  | 'window:edge-snap-preview'
  | 'window:edge-snap-preview-clear'
  | 'window:edge-snapped'
  | 'window:moved'
  | 'window:resized'
  | 'window:child-opened'
  | 'window:child-closed';

const DEFAULT_WIDTH = 640;
const DEFAULT_HEIGHT = 480;
const BASE_Z = 100;
/** 視窗 z-index 上限；超過時自動正規化，確保低於 Dock/Toolbar（預設 9999） */
const MAX_Z = 8999;
const CASCADE_OFFSET = 30;

/** 读取元素首个动画的实际时长（毫秒）；无动画或减少动态效果时为 0 */
function readAnimationDurationMs(el: HTMLElement): number {
  if (typeof window === 'undefined' || typeof window.getComputedStyle !== 'function') return 0;
  const style = window.getComputedStyle(el);
  if (style.animationName === 'none' || style.animationName === '') return 0;
  let longest = 0;
  for (const raw of style.animationDuration.split(',')) {
    const part = raw.trim();
    if (part.endsWith('ms')) longest = Math.max(longest, Number.parseFloat(part) || 0);
    else if (part.endsWith('s')) longest = Math.max(longest, (Number.parseFloat(part) || 0) * 1000);
  }
  return longest;
}

/** 读取元素上的 CSS 变量时长（毫秒），无值或无法解析时返回回退值 */
function readCssDurationMs(el: HTMLElement, name: string, fallback: number): number {
  if (typeof window === 'undefined' || typeof window.getComputedStyle !== 'function') return fallback;
  const raw = window.getComputedStyle(el).getPropertyValue(name).trim();
  if (raw.endsWith('ms')) return Number.parseFloat(raw) || fallback;
  if (raw.endsWith('s')) return (Number.parseFloat(raw) || 0) * 1000 || fallback;
  return fallback;
}

/** 读取元素上的 CSS 变量缓动函数，无值时返回回退值 */
function readCssToken(el: HTMLElement, name: string, fallback: string): string {
  if (typeof window === 'undefined' || typeof window.getComputedStyle !== 'function') return fallback;
  const raw = window.getComputedStyle(el).getPropertyValue(name).trim();
  return raw === '' ? fallback : raw;
}

/** 是否启用了减少动态效果偏好 */
function prefersReducedMotion(): boolean {
  return (
    typeof window !== 'undefined' &&
    typeof window.matchMedia === 'function' &&
    window.matchMedia('(prefers-reduced-motion: reduce)').matches
  );
}

export type EdgeSnapTarget = 'maximize' | 'left' | 'right';
export type EdgeSnapEvent = WindowState & { edgeSnapTarget: EdgeSnapTarget };
export type EdgeSnapPreviewEvent = { id: string; edgeSnapTarget: EdgeSnapTarget };

export interface WindowManagerOptions {
  /** 視窗容器，預設為 document.body */
  container?: HTMLElement;
  /** 節流毫秒數，預設 16 */
  throttleMs?: number;
  /**
   * Isolated 模式：視窗改用 position:absolute，限制在容器範圍內。
   * 適合文件頁面的內嵌 demo 區塊，或頁面中的局部桌面。
   * 啟用後容器會自動加上 dp-isolated CSS class。
   */
  isolated?: boolean;
  /**
   * 啟用視窗拖曳時的 Snap 吸附功能，預設 true。
   * 拖曳到容器邊緣或其他視窗邊緣時，自動對齊並顯示藍色 guide 線。
   */
  snap?: boolean;
  /**
   * Snap 吸附感應距離（px），預設 20。
   * 視窗距離吸附目標小於此值時觸發吸附。
   */
  snapThreshold?: number;
  /**
   * 視窗與視窗之間的吸附間距（px），預設 0。
   * 大於 0 時，兩視窗對齊後會保留指定像素的空隙；容器邊緣不受影響。
   */
  snapGap?: number;
  /**
   * Windows-like edge snap preview. When enabled, dragging a resizable window pointer
   * to the top edge previews maximize; left/right pointer edges preview half-screen placement.
   * Requires `snap !== false`. Default true.
   */
  edgeSnap?: boolean;
  /**
   * Pointer distance from container edge that activates edge snap preview. Defaults to snapThreshold.
   */
  edgeSnapThreshold?: number;
  /**
   * 保留字段以相容原 DeskPane 调用；本 fork 不自行注入样式，样式由宿主统一加载。
   */
  injectStyles?: boolean;
  /**
   * 最大化視窗從標題列拖曳超過此距離後，自動解除最大化並接續拖曳。
   * 預設 12px；設為較大值可避免輕微誤拖，設為 0 可立即觸發。
   */
  maximizedDragRestoreThreshold?: number;
  /** 視窗控制按鈕的本地化文字；未提供時使用預設英文 */
  labels?: Partial<WindowLabels>;
}

interface ManagedWindow {
  /** Mutable runtime state used by WindowManager and emitted as copied snapshots. */
  state: WindowState;
  /** DOM nodes created by DOMRenderer for this window. */
  elements: WindowElements;
  /** Owns pointer listeners for dragging/resizing; must be destroyed with the window. */
  dragResize: DragResizeHandler;
}

export class WindowManager {
  private readonly _wins = new Map<string, ManagedWindow>();
  private _zCounter = BASE_Z;
  private _cascadeCount = 0;
  private readonly _container: HTMLElement;
  private readonly _throttleMs: number;
  private readonly _isolated: boolean;
  private readonly _snapEnabled: boolean;
  private readonly _snapThreshold: number;
  private _snapGap: number;
  private readonly _edgeSnapEnabled: boolean;
  private readonly _edgeSnapThreshold: number;
  private readonly _maximizedDragRestoreThreshold: number;
  private readonly _labels: WindowLabels;
  private _guideV: HTMLElement | null = null;
  private _guideH: HTMLElement | null = null;
  private _edgeSnapPreviewEl: HTMLElement | null = null;
  private _activeEdgeSnap: { id: string; target: EdgeSnapTarget } | null = null;
  /** 子視窗內容啟動監聽清理函式 */
  private readonly _iframeCleanups = new Map<string, () => void>();
  /** 視窗失焦後點擊 iframe 時的啟動兜底 */
  private readonly _onWindowBlur = (): void => {
    const active = document.activeElement;
    if (!(active instanceof HTMLIFrameElement)) return;
    this._wins.forEach((win, id) => {
      const content = win.state.content;
      if (content === active) this._activateWindow(id);
    });
  };
  /** 父視窗 → 子視窗 ID Set（一對多） */
  private readonly _children = new Map<string, Set<string>>();
  /** Modal 子視窗 → 它在父視窗上的遮罩 DOM 元素 */
  private readonly _modalOverlays = new Map<string, HTMLElement>();
  private _resizeObserver: ResizeObserver | null = null;
  /** 已逻辑关闭、正在播放关闭动画的窗口 */
  private readonly _closingWindows = new Set<ManagedWindow>();
  /** 关闭动画清理函数（解绑动画监听与定时器） */
  private readonly _closeCleanups = new Map<ManagedWindow, () => void>();
  /** 最小化动画取消函数，按窗口标识索引 */
  private readonly _minimizeCleanups = new Map<string, () => void>();
  /** 最大化/还原几何过渡动画，按窗口标识索引 */
  private readonly _boundsAnimations = new Map<string, Animation>();
  readonly events: EventBus;

  constructor(opts: WindowManagerOptions = {}) {
    this._container = opts.container ?? document.body;
    this._throttleMs = opts.throttleMs ?? 16;
    this._isolated = opts.isolated ?? false;
    this._snapEnabled = opts.snap ?? true;
    this._snapThreshold = opts.snapThreshold ?? 20;
    this._snapGap = opts.snapGap ?? 0;
    this._edgeSnapEnabled = this._snapEnabled && (opts.edgeSnap ?? true);
    this._edgeSnapThreshold = opts.edgeSnapThreshold ?? this._snapThreshold;
    this._maximizedDragRestoreThreshold = opts.maximizedDragRestoreThreshold ?? 12;
    this._labels = { ...DEFAULT_WINDOW_LABELS, ...opts.labels };
    this.events = new EventBus();
    if (this._isolated) {
      this._container.classList.add('dp-isolated');
    }
    window.addEventListener('blur', this._onWindowBlur);
    this._setupResizeObserver();
  }

  // ─────────────────────────────────────────
  // Public API
  // ─────────────────────────────────────────

  /**
   * 開啟視窗。若 ID 已存在，恢復並聚焦；否則建立新視窗。
   *
   * 維護注意：
   * - `WindowState` 是內部可變狀態；事件一律 emit 淺拷貝，避免外部改到內部。
   * - `parentId/modal` 必須在 DOM 建立後才掛 overlay，因為 overlay 掛在父視窗 root。
   * - `content` 可能是使用者的 HTMLElement，也可能被 layout auto-detect 移動子節點。
   */
  open(config: WindowConfig): WindowState {
    const existing = this._wins.get(config.id);
    if (existing) {
      this.restore(config.id);
      this.focus(config.id);
      return existing.state;
    }
    // 同 ID 的旧窗口可能仍在播放关闭动画，先立即移除，避免新旧窗口重叠与残留节点
    this._discardClosingWindow(config.id);

    const offset = (this._cascadeCount++ % 10) * CASCADE_OFFSET;
    const cw = this._isolated ? this._container.offsetWidth : window.innerWidth;
    const ch = this._isolated ? this._container.offsetHeight : window.innerHeight;
    const w = config.width ?? DEFAULT_WIDTH;
    const h = config.height ?? DEFAULT_HEIGHT;
    const rawX = config.x ?? 60 + offset;
    const rawY = config.y ?? 60 + offset;
    const state: WindowState = {
      id: config.id,
      title: config.title,
      icon: config.icon,
      label: config.label,
      slotType: config.slotType ?? 'dom',
      content: config.content,
      x: cw > 0 ? Math.max(0, Math.min(rawX, cw - Math.min(w, cw))) : rawX,
      y: ch > 0 ? Math.max(0, Math.min(rawY, ch - Math.min(h, ch))) : rawY,
      width: w,
      height: h,
      zIndex: ++this._zCounter,
      isMaximized: false,
      isMinimized: false,
      isActive: true,
      resizable: config.resizable ?? true,
      props: config.props,
      parentId: config.parentId,
      modal: config.modal ?? false,
    };

    // 子視窗：z-index 必須高於父視窗；否則 modal overlay 或子視窗會被父視窗蓋住。
    if (state.parentId) {
      const parentWin = this._wins.get(state.parentId);
      if (parentWin) {
        state.zIndex = Math.max(state.zIndex, parentWin.state.zIndex + 1);
        this._zCounter = Math.max(this._zCounter, state.zIndex);
      }
    }

    const elements = createWindowDOM(state, this._labels);
    this._container.appendChild(elements.root);
    this._playTransientAnimation(elements.root, 'dp-entering');

    const dragResize = new DragResizeHandler(elements.root, elements.header, {
      throttleMs: this._throttleMs,
      resizable: state.resizable,
      containerEl: this._isolated ? this._container : undefined,
      snapFn: this._snapEnabled ? this._buildSnapFn(state.id) : undefined,
      resizeSnapFn: this._snapEnabled ? this._buildResizeSnapFn(state.id) : undefined,
      maximizedDragRestoreThreshold: this._maximizedDragRestoreThreshold,
      isMaximized: () => state.isMaximized,
      onMaximizedDragRestore: (clientX, clientY, ratioX, offsetY) =>
        this._restoreMaximizedForDrag(state.id, clientX, clientY, ratioX, offsetY),
      isEdgeSnapped: () => state._edgeSnapped !== undefined && !state.isMaximized,
      onEdgeSnapDragRestore: (clientX, clientY, ratioX, offsetY) =>
        this._restoreEdgeSnappedForDrag(state.id, clientX, clientY, ratioX, offsetY),
      onDragStart: () => {
        this._cancelBoundsAnimation(state.id);
        this.events.emit<WindowState>('window:drag-start', { ...state });
      },
      onDrag: (x, y) => {
        state.x = x;
        state.y = y;
        this.events.emit<WindowState>('window:moved', { ...state });
      },
      onDragEnd: () => {
        this._applyEdgeSnap(state.id);
        this._hideSnapGuides();
        this._hideEdgeSnapPreview();
        this.events.emit<WindowState>('window:drag-end', { ...state });
      },
      onResizeStart: () => {
        this._cancelBoundsAnimation(state.id);
        // 手動調整大小後不再視為側邊吸附狀態，避免之後拖曳時還原成舊尺寸
        if (state._edgeSnapped !== undefined) {
          state._edgeSnapped = undefined;
          delete state._snapGeometry;
        }
        this.events.emit<WindowState>('window:resize-start', { ...state });
      },
      onResize: (x, y, w, h) => {
        state.x = x;
        state.y = y;
        state.width = w;
        state.height = h;
        this.events.emit<WindowState>('window:resized', { ...state });
      },
      onResizeEnd: () => {
        this._hideSnapGuides();
        this.events.emit<WindowState>('window:resize-end', { ...state });
      },
    });

    // 綁定標題列按鈕
    elements.btnMin.addEventListener('click', () => this.minimize(state.id));
    const toggleMaximize = (): void => {
      if (state.isMaximized) {
        // 標題列按鈕點還原：強制完整還原到最大化前的幾何
        state.isMaximized = false; // 清掉旗標讓 restore() 走完整還原路徑
        this.restore(state.id);
      } else {
        this.maximize(state.id);
      }
    };
    elements.btnMax.addEventListener('click', toggleMaximize);
    elements.header.addEventListener('dblclick', (event) => {
      const target = event.target;
      if (target instanceof Element && target.closest('.dp-btn, [data-dp-header-action]') !== null) return;
      toggleMaximize();
      this.focus(state.id);
    });
    elements.btnClose.addEventListener('click', () => this.close(state.id));

    // 點擊視窗任意處 → 聚焦
    elements.root.addEventListener('mousedown', () => this.focus(state.id), true);

    const managed: ManagedWindow = { state, elements, dragResize };
    this._wins.set(state.id, managed);
    this._bindContentActivation(state.id, state.content, elements.root);

    // 建立父子關係。這份 map 是 Dock 群組預覽、modal 阻擋、cascade close 的共同來源。
    if (state.parentId) {
      if (!this._children.has(state.parentId)) {
        this._children.set(state.parentId, new Set());
      }
      this._children.get(state.parentId)!.add(state.id);

      // Modal：在父視窗插入遮罩層
      if (state.modal) {
        this._attachModalOverlay(state.parentId, state.id);
      }

      this.events.emit('window:child-opened', { parentId: state.parentId, childId: state.id });
    }

    this._deactivateOthers(state.id);
    elements.root.classList.add('dp-active');

    this.events.emit<WindowState>('window:opened', { ...state });
    return state;
  }

  /**
   * 關閉並銷毀視窗
   *
   * 關閉父視窗時會遞迴關閉子視窗；關閉子視窗時只解除父子關係與 modal overlay。
   * 順序很重要：先移除目前視窗，再 cascade 子視窗，可避免 child close 再次碰到已移除的父 DOM。
   */
  close(id: string): void {
    const win = this._wins.get(id);
    if (!win) return;

    const cancelMinimize = this._minimizeCleanups.get(id);
    if (cancelMinimize) cancelMinimize();
    this._cancelBoundsAnimation(id);

    const parentId = win.state.parentId;
    this._wins.delete(id);
    win.dragResize.destroy();
    this._iframeCleanups.get(id)?.();
    this._iframeCleanups.delete(id);

    // 子視窗關閉：清除父子關係 + 移除遮罩
    if (parentId) {
      const siblings = this._children.get(parentId);
      if (siblings) {
        siblings.delete(id);
        if (siblings.size === 0) this._children.delete(parentId);
      }
      // 移除此子視窗對應的 modal overlay
      this._detachModalOverlay(id);
      this.events.emit('window:child-closed', { parentId, childId: id });
    }

    // 如果這個視窗有子視窗，一併關閉（深度優先）
    const children = this._children.get(id);
    if (children && children.size > 0) {
      [...children].forEach((childId) => this.close(childId));
    }
    this._children.delete(id);

    const root = win.elements.root;
    this._closingWindows.add(win);

    // 已最小化或正在最小化：直接完成关闭，不播放不可见的退出动画
    if (win.state.isMinimized) {
      this._finalizeClose(win);
      return;
    }

    root.classList.remove('dp-entering', 'dp-restoring', 'dp-minimizing');
    root.classList.add('dp-closing');

    const duration = readAnimationDurationMs(root);
    if (duration <= 0) {
      this._finalizeClose(win);
      return;
    }

    let settled = false;
    let timer = 0;
    const teardown = (): void => {
      root.removeEventListener('animationend', onEnd);
      root.removeEventListener('animationcancel', onEnd);
      window.clearTimeout(timer);
      this._closeCleanups.delete(win);
    };
    const finish = (): void => {
      if (settled) return;
      settled = true;
      teardown();
      this._finalizeClose(win);
    };
    const onEnd = (event: AnimationEvent): void => {
      if (event.target === root) finish();
    };
    this._closeCleanups.set(win, () => {
      if (settled) return;
      settled = true;
      teardown();
      root.classList.remove('dp-closing');
    });
    root.addEventListener('animationend', onEnd);
    root.addEventListener('animationcancel', onEnd);
    timer = window.setTimeout(finish, duration + 80);
  }

  /** 立即丢弃指定 ID 仍处于关闭动画中的旧窗口（不派发 closed 事件） */
  private _discardClosingWindow(id: string): void {
    for (const win of [...this._closingWindows]) {
      if (win.state.id !== id) continue;
      const cleanup = this._closeCleanups.get(win);
      if (cleanup) cleanup();
      else this._closeCleanups.delete(win);
      this._closingWindows.delete(win);
      win.elements.root.remove();
    }
  }

  /** 完成关闭动画后的真正清理与收尾事件 */
  private _finalizeClose(win: ManagedWindow): void {
    if (!this._closingWindows.delete(win)) return;
    const cleanup = this._closeCleanups.get(win);
    if (cleanup) cleanup();
    else this._closeCleanups.delete(win);
    win.elements.root.remove();
    const id = win.state.id;
    // 关闭动画期间同 ID 窗口已重新打开时，不误关闭新窗口
    if (this._wins.has(id)) return;
    this.events.emit('window:closed', { id });
    this._focusTopWindow();
  }

  /** 捕获窗口当前视觉边界；无法获取有效尺寸时返回 null */
  private _captureBounds(win: ManagedWindow): DOMRect | null {
    const root = win.elements.root;
    if (typeof root.getBoundingClientRect !== 'function') return null;
    const rect = root.getBoundingClientRect();
    if (rect.width <= 0 || rect.height <= 0) return null;
    return rect;
  }

  /** 取消窗口进行中的最大化/还原几何过渡动画 */
  private _cancelBoundsAnimation(id: string): void {
    const animation = this._boundsAnimations.get(id);
    if (animation === undefined) return;
    this._boundsAnimations.delete(id);
    animation.cancel();
    this._wins.get(id)?.elements.root.classList.remove('dp-bounds-animating');
  }

  /** 使用 FLIP transform 播放最大化/还原的几何过渡，避免触发布局重排 */
  private _playBoundsTransition(win: ManagedWindow, from: DOMRect | null): void {
    const root = win.elements.root;
    if (from === null || prefersReducedMotion() || typeof root.animate !== 'function') return;
    const to = root.getBoundingClientRect();
    if (to.width <= 0 || to.height <= 0) return;
    const dx = from.left - to.left;
    const dy = from.top - to.top;
    const sx = from.width / to.width;
    const sy = from.height / to.height;
    if (Math.abs(dx) < 0.5 && Math.abs(dy) < 0.5 && Math.abs(sx - 1) < 0.005 && Math.abs(sy - 1) < 0.005) {
      return;
    }
    const duration = readCssDurationMs(root, '--duration-medium', 300);
    const easing = readCssToken(root, '--ease-standard', 'cubic-bezier(0.24, 1, 0.4, 1)');
    let animation: Animation;
    try {
      animation = root.animate(
        [
          { transform: `translate(${dx}px, ${dy}px) scale(${sx}, ${sy})`, transformOrigin: '0 0' },
          { transform: 'translate(0px, 0px) scale(1, 1)', transformOrigin: '0 0' },
        ],
        { duration, easing, fill: 'both' },
      );
    } catch {
      return;
    }
    const id = win.state.id;
    this._boundsAnimations.set(id, animation);
    root.classList.add('dp-bounds-animating');
    const cleanup = (finished: boolean): void => {
      if (this._boundsAnimations.get(id) !== animation) return;
      this._boundsAnimations.delete(id);
      root.classList.remove('dp-bounds-animating');
      if (finished) animation.cancel();
    };
    animation.addEventListener('finish', () => cleanup(true));
    animation.addEventListener('cancel', () => cleanup(false));
  }

  /** 播放一次性进入/恢复动画，结束后移除 class */
  private _playTransientAnimation(root: HTMLElement, className: string): void {
    root.classList.remove(className);
    root.classList.add(className);
    const duration = readAnimationDurationMs(root);
    if (duration <= 0) {
      root.classList.remove(className);
      return;
    }
    let settled = false;
    let timer = 0;
    const finish = (): void => {
      if (settled) return;
      settled = true;
      root.removeEventListener('animationend', onEnd);
      root.removeEventListener('animationcancel', onEnd);
      window.clearTimeout(timer);
      root.classList.remove(className);
    };
    const onEnd = (event: AnimationEvent): void => {
      if (event.target === root) finish();
    };
    root.addEventListener('animationend', onEnd);
    root.addEventListener('animationcancel', onEnd);
    timer = window.setTimeout(finish, duration + 80);
  }

  /**
   * 當 z-index 計數器逼近上限時，將所有視窗的 z-index 正規化回
   * [BASE_Z+1 … BASE_Z+N]，保留原本的堆疊順序。
   * 確保視窗 z-index 永遠低於 Dock/Toolbar（9999）。
   */
  private _normalizeZ(): void {
    if (this._zCounter < MAX_Z) return;
    const sorted = Array.from(this._wins.values()).sort((a, b) => a.state.zIndex - b.state.zIndex);
    sorted.forEach((w, i) => {
      w.state.zIndex = BASE_Z + 1 + i;
      w.elements.root.style.zIndex = String(w.state.zIndex);
    });
    this._zCounter = BASE_Z + sorted.length;
  }

  /**
   * 聚焦視窗：置頂 zIndex，設定 isActive
   *
   * 子視窗有兩個特殊規則：
   * - 聚焦父視窗時，所有子視窗一起置頂，保持「子永遠高於父」。
   * - 聚焦子視窗時，父視窗也要接近頂層，但 z-index 仍低於子視窗。
   */
  focus(id: string): void {
    const win = this._wins.get(id);
    if (!win || win.state.isActive) return;
    this._normalizeZ();
    this._deactivateOthers(id);
    win.state.zIndex = ++this._zCounter;
    win.state.isActive = true;
    win.elements.root.style.zIndex = String(win.state.zIndex);
    win.elements.root.classList.add('dp-active');
    if (win.state.isMinimized) this.restore(id);

    // 將此視窗的所有子視窗一起置頂（子視窗必須高於父視窗）
    const children = this._children.get(id);
    if (children && children.size > 0) {
      [...children].forEach((childId) => {
        const child = this._wins.get(childId);
        if (!child) return;
        child.state.zIndex = ++this._zCounter;
        child.elements.root.style.zIndex = String(child.state.zIndex);
        // 子視窗也要一起顯示（若已最小化）
        if (child.state.isMinimized) {
          child.state.isMinimized = false;
          child.elements.root.classList.remove('dp-minimized');
        }
      });
    }

    // 如果此視窗是子視窗，同時帶起父視窗（父視窗 z-index 仍低於子）
    if (win.state.parentId) {
      const parent = this._wins.get(win.state.parentId);
      if (parent && !parent.state.isActive) {
        const childZ = win.state.zIndex;
        // 父視窗置於子視窗之後提升，但不超過子視窗
        parent.state.zIndex = childZ - 1;
        parent.elements.root.style.zIndex = String(parent.state.zIndex);
      }
    }

    this.events.emit<WindowState>('window:focused', { ...win.state });
  }

  /**
   * Re-emit focus for the topmost visible window.
   * Useful when a preserved workspace becomes active again and its previous
   * active window needs to resync dock/focus state.
   */
  activateTopWindow(): void {
    this._focusTopWindow();
  }

  /**
   * 最小化（隱藏 DOM，保留狀態）
   *
   * 注意：minimize 會清掉 isActive。這讓使用者點 Dock restore 時，
   * focus() 不會因為「已 active」而提早返回。
   */
  minimize(id: string): void {
    const win = this._wins.get(id);
    if (!win || win.state.isMinimized || this._minimizeCleanups.has(id)) return;
    this._cancelBoundsAnimation(id);
    win.state.isMinimized = true;
    win.state.isActive = false;
    const root = win.elements.root;
    root.classList.remove('dp-active', 'dp-entering', 'dp-restoring');
    root.classList.add('dp-minimizing');

    const finish = (): void => {
      if (this._wins.get(id) !== win) return;
      root.classList.remove('dp-minimizing');
      root.classList.add('dp-minimized');
      this.events.emit<WindowState>('window:minimized', { ...win.state });
      this._focusTopWindow();
    };

    const duration = readAnimationDurationMs(root);
    if (duration <= 0) {
      finish();
    } else {
      let settled = false;
      let timer = 0;
      const teardown = (): void => {
        root.removeEventListener('animationend', onEnd);
        root.removeEventListener('animationcancel', onEnd);
        window.clearTimeout(timer);
        this._minimizeCleanups.delete(id);
      };
      const settle = (): void => {
        if (settled) return;
        settled = true;
        teardown();
        finish();
      };
      const onEnd = (event: AnimationEvent): void => {
        if (event.target === root) settle();
      };
      this._minimizeCleanups.set(id, () => {
        if (settled) return;
        settled = true;
        teardown();
        root.classList.remove('dp-minimizing');
      });
      root.addEventListener('animationend', onEnd);
      root.addEventListener('animationcancel', onEnd);
      timer = window.setTimeout(settle, duration + 80);
    }

    // 同時最小化所有子視窗
    const children = this._children.get(id);
    if (children) {
      [...children].forEach((childId) => {
        const child = this._wins.get(childId);
        if (child && !child.state.isMinimized) {
          this._minimizeCleanups.get(childId)?.();
          child.state.isMinimized = true;
          child.state.isActive = false;
          child.elements.root.classList.add('dp-minimized');
          child.elements.root.classList.remove('dp-active', 'dp-minimizing', 'dp-restoring');
        }
      });
    }
  }

  /**
   * 最大化
   *
   * 最大化不直接寫入 left/top/width/height，而是交給 CSS class `dp-maximized`。
   * 原始幾何存在 `_savedGeometry`，讓 restore 可以回到最大化前的位置與大小。
   */
  maximize(id: string): void {
    const win = this._wins.get(id);
    if (!win || !win.state.resizable) return;
    // 若已最大化但被最小化，只需還原（顯示最大化視窗）
    if (win.state.isMaximized) {
      if (win.state.isMinimized) this.restore(id);
      return;
    }
    const root = win.elements.root;
    const before = this._captureBounds(win);
    this._cancelBoundsAnimation(id);

    // 儲存幾何快照
    win.state._savedGeometry = {
      x: win.state.x,
      y: win.state.y,
      width: win.state.width,
      height: win.state.height,
    };
    win.state.isMaximized = true;
    win.state.isMinimized = false;
    root.classList.remove('dp-minimized', 'dp-entering', 'dp-restoring', 'dp-minimizing');
    root.classList.add('dp-maximized');
    win.elements.btnMax.textContent = '❐';
    win.elements.btnMax.setAttribute('aria-label', this._labels.restore);
    this.focus(id);
    this._playBoundsTransition(win, before);
    this.events.emit<WindowState>('window:maximized', { ...win.state });
  }

  /**
   * 從「最大化標題列拖曳」解除最大化。
   *
   * Windows-like 行為重點：
   * - 用滑鼠在最大化視窗寬度中的比例 ratioX，換算還原後視窗的 x。
   * - y 則保留滑鼠在標題列內的 offset，讓拖曳不跳手。
   * - 移除 dp-maximized 後立即 applyGeometry，DragResizeHandler 同一輪 move 會接著更新位置。
   */
  private _restoreMaximizedForDrag(
    id: string,
    clientX: number,
    clientY: number,
    ratioX: number,
    offsetY: number,
  ): { x: number; y: number } | null {
    const win = this._wins.get(id);
    if (!win || !win.state.isMaximized || !win.state.resizable) return null;
    this._cancelBoundsAnimation(id);

    const saved = win.state._savedGeometry ?? {
      x: win.state.x,
      y: win.state.y,
      width: win.state.width,
      height: win.state.height,
    };
    const containerRect = this._isolated ? this._container.getBoundingClientRect() : { left: 0, top: 0 };
    const cw = this._isolated ? this._container.offsetWidth : window.innerWidth;
    const ch = this._isolated ? this._container.offsetHeight : window.innerHeight;
    const minVisible = 80;

    const width = cw > 0 ? Math.min(saved.width, cw) : saved.width;
    const height = ch > 0 ? Math.min(saved.height, ch) : saved.height;
    let x = clientX - containerRect.left - width * ratioX;
    let y = clientY - containerRect.top - offsetY;

    if (cw > 0) x = Math.max(0, Math.min(x, cw - Math.min(width, minVisible)));
    if (ch > 0) y = Math.max(0, Math.min(y, ch - Math.min(height, minVisible)));

    win.state.isMaximized = false;
    win.state.isMinimized = false;
    win.state.x = x;
    win.state.y = y;
    win.state.width = width;
    win.state.height = height;
    delete win.state._savedGeometry;
    win.elements.root.classList.remove('dp-maximized', 'dp-minimized');
    win.elements.btnMax.textContent = '□';
    win.elements.btnMax.setAttribute('aria-label', this._labels.maximize);
    applyGeometry(win.elements.root, win.state);
    this.events.emit<WindowState>('window:maximized-drag-restored', { ...win.state });
    this.events.emit<WindowState>('window:restored', { ...win.state });

    return { x, y };
  }

  /**
   * 從「左右側吸附狀態」拖曳離開時，還原吸附前的尺寸與位置。
   * 與最大化拖曳還原一致：以滑鼠在吸附後寬度中的比例換算還原 x，
   * 並由 DragResizeHandler 重算 drag offset，接續同一次拖曳。
   */
  private _restoreEdgeSnappedForDrag(
    id: string,
    clientX: number,
    clientY: number,
    ratioX: number,
    offsetY: number,
  ): { x: number; y: number } | null {
    const win = this._wins.get(id);
    if (!win || win.state._edgeSnapped === undefined || win.state.isMaximized || !win.state.resizable) return null;
    this._cancelBoundsAnimation(id);

    const saved = win.state._snapGeometry ?? {
      x: win.state.x,
      y: win.state.y,
      width: win.state.width,
      height: win.state.height,
    };
    const containerRect = this._isolated ? this._container.getBoundingClientRect() : { left: 0, top: 0 };
    const cw = this._isolated ? this._container.offsetWidth : window.innerWidth;
    const ch = this._isolated ? this._container.offsetHeight : window.innerHeight;
    const minVisible = 80;

    const width = cw > 0 ? Math.min(saved.width, cw) : saved.width;
    const height = ch > 0 ? Math.min(saved.height, ch) : saved.height;
    let x = clientX - containerRect.left - width * ratioX;
    let y = clientY - containerRect.top - offsetY;

    if (cw > 0) x = Math.max(0, Math.min(x, cw - Math.min(width, minVisible)));
    if (ch > 0) y = Math.max(0, Math.min(y, ch - Math.min(height, minVisible)));

    win.state.isMinimized = false;
    win.state.x = x;
    win.state.y = y;
    win.state.width = width;
    win.state.height = height;
    win.state._edgeSnapped = undefined;
    delete win.state._snapGeometry;
    win.elements.root.classList.remove('dp-minimized');
    applyGeometry(win.elements.root, win.state);
    this.events.emit<WindowState>('window:resized', { ...win.state });
    this.events.emit<WindowState>('window:restored', { ...win.state });

    return { x, y };
  }

  /**
   * 還原：
   * - 若視窗是「最大化狀態下被最小化」→ 僅移除最小化，保持最大化
   * - 若只是最大化 → 還原到最大化前的幾何
   * - 若只是最小化 → 還原到原始幾何
   *
   * 這裡不直接呼叫 focus()；呼叫端通常已經知道是否要聚焦。
   * open(existing) 會 restore 後再 focus，以避免最小化視窗恢復但 Dock active 狀態不同步。
   */
  restore(id: string): void {
    const win = this._wins.get(id);
    if (!win) return;

    const root = win.elements.root;
    const wasMinimized = win.state.isMinimized;
    const cancelMinimize = this._minimizeCleanups.get(id);
    if (cancelMinimize) cancelMinimize();

    const wasMaximized = win.state.isMaximized;
    // 從最大化還原時（按鈕點還原會先清掉 isMaximized 旗標），以視覺狀態判斷是否播放幾何動畫
    const fromMaximizedView = root.classList.contains('dp-maximized');
    const boundsBefore = !wasMinimized && fromMaximizedView ? this._captureBounds(win) : null;
    win.state.isMinimized = false;
    root.classList.remove('dp-minimized');
    if (wasMinimized) {
      root.classList.remove('dp-entering');
      this._playTransientAnimation(root, 'dp-restoring');
    }

    if (wasMaximized) {
      // 最大化狀態：只解除最小化，維持最大化視覺
      root.classList.add('dp-maximized');
      this.events.emit<WindowState>('window:restored', { ...win.state });
      return;
    }

    // 完全還原（從最大化按鈕點還原，或單純取消最小化）
    if (fromMaximizedView) this._cancelBoundsAnimation(id);
    win.state.isMaximized = false;
    root.classList.remove('dp-maximized');
    win.elements.btnMax.textContent = '□';
    win.elements.btnMax.setAttribute('aria-label', this._labels.maximize);
    if (win.state._savedGeometry) {
      const g = win.state._savedGeometry;
      win.state.x = g.x;
      win.state.y = g.y;
      win.state.width = g.width;
      win.state.height = g.height;
      applyGeometry(root, win.state);
      delete win.state._savedGeometry;
    }
    this._playBoundsTransition(win, boundsBefore);

    // 同時 restore 所有子視窗
    const children = this._children.get(id);
    if (children) {
      [...children].forEach((childId) => {
        const child = this._wins.get(childId);
        if (child && child.state.isMinimized) {
          child.state.isMinimized = false;
          child.elements.root.classList.remove('dp-minimized');
        }
      });
    }

    this.events.emit<WindowState>('window:restored', { ...win.state });
  }

  /** 取得視窗目前狀態快照（唯讀副本） */
  getState(id: string): Readonly<WindowState> | undefined {
    const win = this._wins.get(id);
    return win ? { ...win.state } : undefined;
  }

  /** 取得視窗 Body DOM 節點，供外部 Wijmo / jQuery 附加內容 */
  getBodyElement(id: string): HTMLElement | undefined {
    return this._wins.get(id)?.elements.body;
  }

  /** 取得標題列自訂動作插槽（位於視窗控制按鈕左側） */
  getHeaderActionsElement(id: string): HTMLElement | undefined {
    return this._wins.get(id)?.elements.headerActions;
  }

  getWindowElement(id: string): HTMLElement | undefined {
    return this._wins.get(id)?.elements.root;
  }

  /** 取得所有視窗 ID 清單 */
  getWindowIds(): string[] {
    return [...this._wins.keys()];
  }

  /** 更新視窗標題 */
  setTitle(id: string, title: string): void {
    const win = this._wins.get(id);
    if (!win) return;
    win.state.title = title;
    win.elements.title.textContent = title;
  }

  /** 更新視窗標題圖示：圖片地址、emoji/文字；留空時使用預設圖示 */
  setIcon(id: string, icon?: string): void {
    const win = this._wins.get(id);
    if (!win) return;
    win.state.icon = icon;
    renderTitleIcon(win.elements.titleIcon, icon);
  }

  /**
   * 動態更新視窗與視窗之間的吸附間距（px）。
   * 設為 0 表示緊貼（預設行為）。
   */
  setSnapGap(gap: number): void {
    this._snapGap = Math.max(0, gap);
  }

  /** 取得所有視窗狀態的快照陣列（供序列化使用） */
  getAllStates(): WindowState[] {
    return [...this._wins.values()].map((w) => ({ ...w.state }));
  }

  /** 取得特定視窗的子視窗 ID 清單 */
  getChildIds(parentId: string): string[] {
    const children = this._children.get(parentId);
    return children ? Array.from(children) : [];
  }

  /** 取得某個視窗所屬的最頂層根視窗 ID */
  getRootWindowId(id: string): string {
    const win = this._wins.get(id);
    if (!win || !win.state.parentId) return id;
    return this.getRootWindowId(win.state.parentId);
  }

  /** 讓視窗出現「搖晃」動畫，提示使用者需先關閉子視窗 */
  shake(id: string): void {
    const win = this._wins.get(id);
    if (!win) return;
    win.elements.root.classList.add('dp-shake');
    setTimeout(() => win.elements.root.classList.remove('dp-shake'), 400);
  }

  /** 銷毀所有視窗，清除事件 */
  destroy(): void {
    for (const id of [...this._boundsAnimations.keys()]) this._cancelBoundsAnimation(id);
    for (const win of [...this._closingWindows]) {
      const cleanup = this._closeCleanups.get(win);
      if (cleanup) cleanup();
      else this._closeCleanups.delete(win);
      this._closingWindows.delete(win);
      win.elements.root.remove();
    }
    this._closeCleanups.clear();
    for (const win of [...this._wins.values()]) {
      const cancelMinimize = this._minimizeCleanups.get(win.state.id);
      if (cancelMinimize) cancelMinimize();
      win.dragResize.destroy();
      win.elements.root.remove();
    }
    this._wins.clear();
    this._minimizeCleanups.clear();
    this._iframeCleanups.forEach((cleanup) => cleanup());
    this._iframeCleanups.clear();
    window.removeEventListener('blur', this._onWindowBlur);
    this._children.clear();
    // 移除所有遮罩
    this._modalOverlays.forEach((el) => el.remove());
    this._modalOverlays.clear();
    this.events.clearAll();
    this._guideV?.remove();
    this._guideH?.remove();
    this._guideV = null;
    this._guideH = null;
    this._edgeSnapPreviewEl?.remove();
    this._edgeSnapPreviewEl = null;
    this._activeEdgeSnap = null;
    this._resizeObserver?.disconnect();
    this._resizeObserver = null;
    if (this._isolated) {
      this._container.classList.remove('dp-isolated');
    }
  }

  // ─────────────────────────────────────────
  // Private helpers
  // ─────────────────────────────────────────

  /** 延遲建立 snap guide 元素（僅需要時才建立） */
  private _ensureGuides(): void {
    if (this._guideV) return;
    this._guideV = document.createElement('div');
    this._guideV.classList.add('dp-snap-guide', 'dp-snap-guide--v');
    this._guideH = document.createElement('div');
    this._guideH.classList.add('dp-snap-guide', 'dp-snap-guide--h');
    this._container.appendChild(this._guideV);
    this._container.appendChild(this._guideH);
  }

  /** 根據 SnapResult 顯示 / 隱藏 guide 線 */
  private _updateSnapGuides(guides: SnapGuide[]): void {
    this._ensureGuides();
    const vGuide = guides.find((g) => g.axis === 'v');
    const hGuide = guides.find((g) => g.axis === 'h');
    if (this._guideV) {
      if (vGuide !== undefined) {
        this._guideV.style.left = `${vGuide.pos}px`;
        this._guideV.style.display = 'block';
      } else {
        this._guideV.style.display = 'none';
      }
    }
    if (this._guideH) {
      if (hGuide !== undefined) {
        this._guideH.style.top = `${hGuide.pos}px`;
        this._guideH.style.display = 'block';
      } else {
        this._guideH.style.display = 'none';
      }
    }
  }

  /** 拖曳結束時隱藏所有 guide 線 */
  private _hideSnapGuides(): void {
    if (this._guideV) this._guideV.style.display = 'none';
    if (this._guideH) this._guideH.style.display = 'none';
  }

  /** 延遲建立 Windows-like edge snap 預覽區塊。 */
  private _ensureEdgeSnapPreview(): HTMLElement {
    if (!this._edgeSnapPreviewEl) {
      this._edgeSnapPreviewEl = document.createElement('div');
      this._edgeSnapPreviewEl.classList.add('dp-edge-snap-preview');
      this._container.appendChild(this._edgeSnapPreviewEl);
    }
    return this._edgeSnapPreviewEl;
  }

  /** 取得可用視窗區域；Desktop 會透過 CSS 變數提供 Dock inset。 */
  private _getWindowAreaBounds(): { x: number; y: number; width: number; height: number } {
    const width = this._isolated ? this._container.offsetWidth : window.innerWidth;
    const height = this._isolated ? this._container.offsetHeight : window.innerHeight;
    const cs = getComputedStyle(this._container);
    const dockTop = parseFloat(cs.getPropertyValue('--dp-dock-inset-top')) || 0;
    const dockRight = parseFloat(cs.getPropertyValue('--dp-dock-inset-right')) || 0;
    const dockBottom = parseFloat(cs.getPropertyValue('--dp-dock-inset-bottom')) || 0;
    const dockLeft = parseFloat(cs.getPropertyValue('--dp-dock-inset-left')) || 0;
    return {
      x: dockLeft,
      y: dockTop,
      width: Math.max(0, width - dockLeft - dockRight),
      height: Math.max(0, height - dockTop - dockBottom),
    };
  }

  private _getEdgeSnapRect(target: EdgeSnapTarget): { x: number; y: number; width: number; height: number } {
    const area = this._getWindowAreaBounds();
    if (target === 'left') {
      return { x: area.x, y: area.y, width: Math.floor(area.width / 2), height: area.height };
    }
    if (target === 'right') {
      const width = Math.ceil(area.width / 2);
      return { x: area.x + area.width - width, y: area.y, width, height: area.height };
    }
    return area;
  }

  /** 根據目前滑鼠座標更新邊緣預覽。只預覽，mouseup 才真正套用。 */
  private _updateEdgeSnapPreview(id: string, pointerX: number, pointerY: number): void {
    if (!this._edgeSnapEnabled) return;
    const win = this._wins.get(id);
    if (!win || !win.state.resizable || win.state.parentId || win.state.isMinimized) {
      this._hideEdgeSnapPreview();
      return;
    }

    const area = this._getWindowAreaBounds();
    const threshold = this._edgeSnapThreshold;
    let target: EdgeSnapTarget | null = null;
    if (pointerY <= area.y + threshold) {
      target = 'maximize';
    } else if (pointerX <= area.x + threshold) {
      target = 'left';
    } else if (pointerX >= area.x + area.width - threshold) {
      target = 'right';
    }

    if (!target) {
      this._hideEdgeSnapPreview();
      return;
    }

    const rect = this._getEdgeSnapRect(target);
    const el = this._ensureEdgeSnapPreview();
    el.style.left = `${rect.x}px`;
    el.style.top = `${rect.y}px`;
    el.style.width = `${rect.width}px`;
    el.style.height = `${rect.height}px`;
    el.dataset.edgeSnapTarget = target;
    el.classList.add('dp-edge-snap-preview--visible');
    if (!this._activeEdgeSnap || this._activeEdgeSnap.id !== id || this._activeEdgeSnap.target !== target) {
      this.events.emit<EdgeSnapPreviewEvent>('window:edge-snap-preview', { id, edgeSnapTarget: target });
    }
    this._activeEdgeSnap = { id, target };
  }

  private _hideEdgeSnapPreview(): void {
    const active = this._activeEdgeSnap;
    if (this._edgeSnapPreviewEl) {
      this._edgeSnapPreviewEl.classList.remove('dp-edge-snap-preview--visible');
      delete this._edgeSnapPreviewEl.dataset.edgeSnapTarget;
    }
    this._activeEdgeSnap = null;
    if (active) {
      this.events.emit<{ id: string }>('window:edge-snap-preview-clear', { id: active.id });
    }
  }

  /** mouseup 時套用目前 edge snap 預覽。 */
  private _applyEdgeSnap(id: string): void {
    const active = this._activeEdgeSnap;
    if (!active || active.id !== id) return;
    const target = active.target;
    this._activeEdgeSnap = null;
    this.events.emit<{ id: string }>('window:edge-snap-preview-clear', { id });
    if (target === 'maximize') {
      this.maximize(id);
      const win = this._wins.get(id);
      if (win) this.events.emit<EdgeSnapEvent>('window:edge-snapped', { ...win.state, edgeSnapTarget: target });
      return;
    }

    const win = this._wins.get(id);
    if (!win || !win.state.resizable) return;
    const root = win.elements.root;
    const before = this._captureBounds(win);
    this._cancelBoundsAnimation(id);
    const rect = this._getEdgeSnapRect(target);
    if (win.state._snapGeometry === undefined) {
      win.state._snapGeometry = {
        x: win.state.x,
        y: win.state.y,
        width: win.state.width,
        height: win.state.height,
      };
    }
    win.state._edgeSnapped = target;
    win.state.isMaximized = false;
    win.state.isMinimized = false;
    win.state.x = rect.x;
    win.state.y = rect.y;
    win.state.width = rect.width;
    win.state.height = rect.height;
    root.classList.remove('dp-maximized', 'dp-minimized');
    win.elements.btnMax.textContent = '□';
    win.elements.btnMax.setAttribute('aria-label', this._labels.maximize);
    applyGeometry(root, win.state);
    this._playBoundsTransition(win, before);
    this.events.emit<WindowState>('window:resized', { ...win.state });
    this.events.emit<WindowState>('window:moved', { ...win.state });
    this.events.emit<EdgeSnapEvent>('window:edge-snapped', { ...win.state, edgeSnapTarget: target });
  }

  // ── Modal Overlay helpers ─────────────────────────────

  /**
   * 在父視窗插入 Modal 遮罩層。
   * overlay 附同子視窗 ID 記錄，點擊時觸發對應子視窗的 shake 動畫。
   *
   * overlay 掛在父視窗 root，而不是全域 body。這樣在 isolated workspace、
   * TaskView clone、Desktop 內嵌 demo 中，遮罩都只限制在父視窗範圍。
   */
  private _attachModalOverlay(parentId: string, childId: string): void {
    const parentWin = this._wins.get(parentId);
    if (!parentWin) return;
    // 如果已經有遮罩，不重複插入
    if (this._modalOverlays.has(childId)) return;

    const overlay = createModalOverlay();
    overlay.dataset.dpChildId = childId;

    // 點擊遮罩 → 對應子視窗抓回前景 + shake
    overlay.addEventListener('mousedown', (e) => {
      e.stopPropagation();
      const childWin = this._wins.get(childId);
      if (childWin) {
        // 引導焦點回子視窗
        childWin.state.isActive = false;
        this.focus(childId);
        this.shake(childId);
      }
    });

    parentWin.elements.root.appendChild(overlay);
    this._modalOverlays.set(childId, overlay);
  }

  /**
   * 移除由 childId 產生的 modal 遮罩。
   */
  private _detachModalOverlay(childId: string): void {
    const overlay = this._modalOverlays.get(childId);
    if (overlay) {
      overlay.remove();
      this._modalOverlays.delete(childId);
    }
  }

  /** 點擊視窗內容區（含同源 iframe）時激活視窗；已激活時也重發 focused 供外層同步焦點 */
  private _activateWindow(id: string): void {
    const win = this._wins.get(id);
    if (!win) return;
    if (!win.state.isActive) {
      this.focus(id);
      return;
    }
    this.events.emit<WindowState>('window:focused', { ...win.state });
  }

  /** 為 iframe 內容綁定點擊激活；同源可直接監聽文件，跨域由視窗 blur 兜底 */
  private _bindContentActivation(id: string, content: unknown, root: HTMLElement): void {
    const iframe = content instanceof HTMLIFrameElement ? content : root.querySelector('iframe');
    if (!(iframe instanceof HTMLIFrameElement)) return;
    const activate = (): void => this._activateWindow(id);
    let boundDocument: Document | null = null;
    const detachDocument = (): void => {
      if (boundDocument === null) return;
      boundDocument.removeEventListener('pointerdown', activate, true);
      boundDocument.removeEventListener('focusin', activate, true);
      boundDocument = null;
    };
    const bindDocument = (): void => {
      detachDocument();
      try {
        const doc = iframe.contentWindow?.document;
        if (doc === undefined) return;
        boundDocument = doc;
        doc.addEventListener('pointerdown', activate, true);
        doc.addEventListener('focusin', activate, true);
      } catch {
        // 跨域文檔不可訪問，由視窗 blur 兜底
      }
    };
    const onLoad = (): void => bindDocument();
    iframe.addEventListener('focus', activate);
    iframe.addEventListener('load', onLoad);
    bindDocument();
    this._iframeCleanups.set(id, () => {
      iframe.removeEventListener('focus', activate);
      iframe.removeEventListener('load', onLoad);
      detachDocument();
    });
  }

  private _deactivateOthers(exceptId: string): void {
    this._wins.forEach((win, id) => {
      if (id !== exceptId && win.state.isActive) {
        win.state.isActive = false;
        win.elements.root.classList.remove('dp-active');
      }
    });
  }

  private _focusTopWindow(): void {
    let topId: string | null = null;
    let topZ = -1;
    this._wins.forEach((win, id) => {
      if (!win.state.isMinimized && win.state.zIndex > topZ) {
        topZ = win.state.zIndex;
        topId = id;
      }
    });
    if (topId !== null) {
      // reset so focus() triggers even when the top window already thought it was active
      this.focus(topId);
    }
  }

  /** 監聽容器尺寸變化，自動將視窗夾回可視範圍 */
  private _setupResizeObserver(): void {
    if (typeof ResizeObserver === 'undefined') return;
    const target = this._isolated ? this._container : document.documentElement;
    this._resizeObserver = new ResizeObserver(() => this._clampAllWindows());
    this._resizeObserver.observe(target);
  }

  /** 將所有非最大化、非最小化視窗的位置夾回容器範圍 */
  private _clampAllWindows(): void {
    const cw = this._isolated ? this._container.offsetWidth : window.innerWidth;
    const ch = this._isolated ? this._container.offsetHeight : window.innerHeight;
    if (!cw || !ch) return;
    const MIN_VISIBLE = 80; // 至少保留這麼多 px 在畫面內
    this._wins.forEach((win) => {
      if (win.state.isMinimized || win.state.isMaximized) return;
      const newX = Math.max(0, Math.min(win.state.x, cw - MIN_VISIBLE));
      const newY = Math.max(0, Math.min(win.state.y, ch - MIN_VISIBLE));
      if (newX !== win.state.x || newY !== win.state.y) {
        win.state.x = newX;
        win.state.y = newY;
        applyGeometry(win.elements.root, { x: newX, y: newY });
      }
    });
  }

  /** 取得可供 snap 計算用的其他視窗矩形（排除 excludeId 及最小化/最大化視窗） */
  private _getOtherWindows(excludeId: string): SnapRect[] {
    const others: SnapRect[] = [];
    this._wins.forEach((win, wid) => {
      if (wid !== excludeId && !win.state.isMinimized && !win.state.isMaximized) {
        others.push({ x: win.state.x, y: win.state.y, width: win.state.width, height: win.state.height });
      }
    });
    return others;
  }

  /** 建立拖曳 snap 函式（用於 DragResizeHandler.snapFn） */
  private _buildSnapFn(stateId: string): DragResizeOptions['snapFn'] {
    return (x, y, w, h, pointerX, pointerY) => {
      const cw = this._isolated ? this._container.offsetWidth : window.innerWidth;
      const ch = this._isolated ? this._container.offsetHeight : window.innerHeight;
      const result = snapPosition(
        { x, y, width: w, height: h },
        { width: cw, height: ch },
        this._getOtherWindows(stateId),
        this._snapThreshold,
        this._snapGap,
      );
      this._updateSnapGuides(result.guides);
      this._updateEdgeSnapPreview(stateId, pointerX, pointerY);
      return { x: result.x, y: result.y };
    };
  }

  /** 建立 resize snap 函式（用於 DragResizeHandler.resizeSnapFn） */
  private _buildResizeSnapFn(stateId: string): DragResizeOptions['resizeSnapFn'] {
    return (x, y, w, h, edge) => {
      const cw = this._isolated ? this._container.offsetWidth : window.innerWidth;
      const ch = this._isolated ? this._container.offsetHeight : window.innerHeight;
      const result = snapResize(
        { x, y, width: w, height: h },
        edge,
        { width: cw, height: ch },
        this._getOtherWindows(stateId),
        this._snapThreshold,
        this._snapGap,
      );
      this._updateSnapGuides(result.guides);
      return { x: result.x, y: result.y, width: result.width, height: result.height };
    };
  }
}
