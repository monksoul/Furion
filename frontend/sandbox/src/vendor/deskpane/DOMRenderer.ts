// ============================================================
// DeskPane — DOM Window Renderer
// 負責建立視窗外殼 DOM 節點、注入樣式
// ============================================================

import type { WindowState } from './types';

/** 視窗控制按鈕的本地化文字 */
export interface WindowLabels {
  /** 最小化按鈕 */
  minimize: string;
  /** 最大化按鈕 */
  maximize: string;
  /** 還原按鈕 */
  restore: string;
  /** 關閉按鈕 */
  close: string;
  /** 不可調整大小時的提示 */
  notResizable: string;
}

/** 視窗控制按鈕的預設文字 */
export const DEFAULT_WINDOW_LABELS: WindowLabels = {
  minimize: 'Minimize',
  maximize: 'Maximize',
  restore: 'Restore',
  close: 'Close',
  notResizable: 'This window cannot be resized',
};

export interface WindowElements {
  root: HTMLElement;
  header: HTMLElement;
  titleIcon: HTMLElement;
  title: HTMLElement;
  headerActions: HTMLElement;
  body: HTMLElement;
  btnMin: HTMLButtonElement;
  btnMax: HTMLButtonElement;
  btnClose: HTMLButtonElement;
}

const SVG_NS = 'http://www.w3.org/2000/svg';

/** 判斷圖示字串是圖片地址還是 emoji/文字 */
function isImageSource(icon: string): boolean {
  return /^(?:data:|blob:|https?:|\/)/i.test(icon);
}

/** 建立預設應用圖示（lucide Package，與插件清單的預設圖示一致） */
function createDefaultTitleIcon(): SVGSVGElement {
  const svg = document.createElementNS(SVG_NS, 'svg');
  svg.setAttribute('viewBox', '0 0 24 24');
  svg.setAttribute('fill', 'none');
  svg.setAttribute('stroke', 'currentColor');
  svg.setAttribute('stroke-width', '2');
  svg.setAttribute('stroke-linecap', 'round');
  svg.setAttribute('stroke-linejoin', 'round');
  svg.setAttribute('aria-hidden', 'true');
  const paths = [
    'M11 21.73a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16V8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73z',
    'M12 22V12',
    'm7.5 4.27 9 5.15',
  ];
  for (const d of paths) {
    const path = document.createElementNS(SVG_NS, 'path');
    path.setAttribute('d', d);
    svg.appendChild(path);
  }
  const polyline = document.createElementNS(SVG_NS, 'polyline');
  polyline.setAttribute('points', '3.29 7 12 12 20.71 7');
  svg.appendChild(polyline);
  return svg;
}

/** 渲染視窗標題圖示：圖片地址、emoji/文字或預設圖示 */
export function renderTitleIcon(container: HTMLElement, icon: string | undefined): void {
  container.replaceChildren();
  container.classList.remove('dp-title-icon-image');
  if (icon !== undefined && icon.length > 0) {
    if (isImageSource(icon)) {
      const img = document.createElement('img');
      img.src = icon;
      img.alt = '';
      img.draggable = false;
      container.classList.add('dp-title-icon-image');
      container.appendChild(img);
      return;
    }
    container.textContent = icon;
    return;
  }
  container.appendChild(createDefaultTitleIcon());
}

/** 建立視窗外殼 DOM，回傳各主要元素參照 */
export function createWindowDOM(state: WindowState, labels: WindowLabels = DEFAULT_WINDOW_LABELS): WindowElements {
  const root = document.createElement('div');
  root.classList.add('dp-window');
  if (state.parentId) root.classList.add('dp-child-window');
  root.dataset.dpId = state.id;
  if (state.parentId) root.dataset.dpParentId = state.parentId;
  applyGeometry(root, state);
  root.style.zIndex = String(state.zIndex);

  // ── Header ──
  const header = document.createElement('div');
  header.classList.add('dp-header');

  const titleIcon = document.createElement('span');
  titleIcon.classList.add('dp-title-icon');
  renderTitleIcon(titleIcon, state.icon);

  const title = document.createElement('span');
  title.classList.add('dp-title');
  title.textContent = state.title;

  const headerActions = document.createElement('div');
  headerActions.classList.add('dp-header-actions');
  headerActions.dataset.dpHeaderAction = '';

  const btnMin = createButton('－', 'dp-btn-min', labels.minimize);
  const btnMax = createButton('□', 'dp-btn-max', labels.maximize);
  const btnClose = createButton('✕', 'dp-btn-close', labels.close);

  if (!state.resizable) {
    btnMax.disabled = true;
    btnMax.title = labels.notResizable;
  }

  // 子視窗：隱藏最小化按鈕（符合 Windows 對話框習慣）
  if (state.parentId) {
    btnMin.style.display = 'none';
    btnMin.setAttribute('aria-hidden', 'true');
  }

  header.append(titleIcon, title, headerActions, btnMin, btnMax, btnClose);

  // ── Body ──
  const body = document.createElement('div');
  body.classList.add('dp-body');

  root.append(header, body);

  // 獨立縮放把手層：蓋在 header / iframe 之上，滑鼠靠近視窗四邊時由把手接收事件，
  // 再冒泡到 root 讓 DragResizeHandler 依座標判定方向，避免 iframe 吞掉邊緣事件。
  const resizeLayer = document.createElement('div');
  resizeLayer.classList.add('dp-resize-layer');
  for (const edge of ['n', 's', 'e', 'w', 'nw', 'ne', 'sw', 'se']) {
    const handle = document.createElement('div');
    handle.classList.add('dp-resize-handle', 'dp-resize-' + edge);
    handle.dataset.dpResize = edge;
    resizeLayer.appendChild(handle);
  }
  root.appendChild(resizeLayer);

  // 注入視窗內容（DOM 型別）
  if (state.slotType === 'dom' && state.content instanceof HTMLElement) {
    body.appendChild(state.content);
  }

  return { root, header, titleIcon, title, headerActions, body, btnMin, btnMax, btnClose };
}

/**
 * 建立 Modal 遮罩層（覆蓋父視窗內容，不可操作）。
 * 需插入父視窗的 root 元素內。
 */
export function createModalOverlay(): HTMLElement {
  const el = document.createElement('div');
  el.classList.add('dp-modal-overlay');
  el.setAttribute('aria-hidden', 'true');
  return el;
}

function createButton(text: string, cls: string, ariaLabel: string): HTMLButtonElement {
  const btn = document.createElement('button');
  btn.classList.add('dp-btn', cls);
  btn.textContent = text;
  btn.setAttribute('aria-label', ariaLabel);
  return btn;
}

/** 將 WindowState 的幾何資訊套用到 DOM 元素 */
export function applyGeometry(
  el: HTMLElement,
  state: Partial<Pick<WindowState, 'x' | 'y' | 'width' | 'height'>>,
): void {
  if (state.x !== undefined) el.style.left = `${state.x}px`;
  if (state.y !== undefined) el.style.top = `${state.y}px`;
  if (state.width !== undefined) el.style.width = `${state.width}px`;
  if (state.height !== undefined) el.style.height = `${state.height}px`;
}
