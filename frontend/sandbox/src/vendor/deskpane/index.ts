// 从 DeskPane 核心裁剪而来的本地副本（Apache-2.0），仅保留窗口管理与拖拽缩放能力。
export { WindowManager } from './WindowManager';
export { EventBus } from './EventBus';
export type { WindowState, WindowConfig, SlotType, EventCallback, EdgeSnapTarget } from './types';
export type { WinEvent, WindowManagerOptions, EdgeSnapEvent, EdgeSnapPreviewEvent } from './WindowManager';
export type { WindowLabels } from './DOMRenderer';
export type { SnapRect, SnapGuide, SnapResult } from './SnapHelper';
