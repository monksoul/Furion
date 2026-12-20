/** 控制台模态窗尺寸 */
export const DIALOG_WIDTH = {
  /** 确认类 */
  confirm: 520,
  /** 表单类 */
  form: 640,
  /** 详情类 */
  detail: 760,
  /** 左右分栏的设置类 */
  settings: 920,
} as const;

/** 模态窗最大高度 */
export const DIALOG_MAX_HEIGHT = '85dvh';

/** 模态窗尺寸档位 */
export type DialogSize = keyof typeof DIALOG_WIDTH;
