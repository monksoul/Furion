/**
 * 查询视图解析结果
 *
 * `unknown` 为 true 时地址给的 view 不在白名单内
 */
export interface QueryViewResult<T extends string> {
  /** 解析后的视图 */
  view: T;
  /** 地址视图值未知 */
  unknown: boolean;
}

/**
 * 从查询串读取工作区视图
 *
 * 空值返回默认视图；未知值返回默认视图并置 `unknown`
 *
 * @param raw 地址里的原始 view 值
 * @param views 该工作区允许的视图白名单
 * @param fallback 默认视图
 * @returns 视图与未知标记
 */
export function readQueryView<T extends string>(raw: string | null, views: readonly T[], fallback: T): QueryViewResult<T> {
  if (raw === null || raw.length === 0) return { view: fallback, unknown: false };
  return (views as readonly string[]).includes(raw)
    ? { view: raw as T, unknown: false }
    : { view: fallback, unknown: true };
}
