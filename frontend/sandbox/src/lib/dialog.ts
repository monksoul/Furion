/**
 * 控制台模态窗尺寸
 *
 * 确认、表单与详情三类宽度固定，页面内所有模态窗共用同一档位，
 * 高度统一按动态视口计算，正文在对话框内部滚动。
 */
export const DIALOG_WIDTH = {
  /** 确认类：删除、重启、离开确认。 */
  confirm: 520,
  /** 表单类：安装、配置、受信作者、快捷键。 */
  form: 640,
  /** 详情类：事件负载、日志、健康、残留诊断。 */
  detail: 760
} as const;

/** 模态窗最大高度，留出浏览器界面与安全区。 */
export const DIALOG_MAX_HEIGHT = '85dvh';

/** 模态窗尺寸档位。 */
export type DialogSize = keyof typeof DIALOG_WIDTH;
