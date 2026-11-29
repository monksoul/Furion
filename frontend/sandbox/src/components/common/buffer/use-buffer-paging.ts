'use client';

import { useTablePagination, type TablePlugin } from '@astryxdesign/core/Table';
import { setQueryValue } from '@/lib/query';

/** 服务端分页响应中视图需要的最小字段。 */
export interface BufferPagePayload {
  /** 后端返回的当前页。 */
  page: number;
  /** 每页条数。 */
  pageSize: number;
  /** 总条数。 */
  total: number;
}

/** 事件与日志共用的服务端分页信息。 */
export interface BufferPaging {
  /** 当前页，优先取后端返回值。 */
  currentPage: number;
  /** 每页条数，优先取后端返回值。 */
  pageSize: number;
  /** 总条数。 */
  total: number;
  /** 是否需要显示分页控件。 */
  showPagination: boolean;
  /** 表格内嵌分页插件。 */
  pagination: TablePlugin<Record<string, unknown>>;
  /** 跳到指定页并写入 query。 */
  goToPage: (next: number) => void;
}

/**
 * 读取服务端分页信息并生成表格分页插件
 *
 * 页码、每页条数与总数一律以服务端响应为准；翻页只写 query，
 * 由请求键变化重新取数，本地不对当前页数据切片。
 *
 * @param payload 当前页响应中的分页字段
 * @param requestedPage 地址栏请求的页码，响应未到时作为回退值
 * @param label 分页控件可访问名
 * @returns 视图可直接使用的分页信息
 */
export function useBufferPaging(
  payload: BufferPagePayload | undefined,
  requestedPage: number,
  label: string
): BufferPaging {
  const currentPage = payload?.page ?? requestedPage;
  const pageSize = payload?.pageSize ?? 20;
  const total = payload?.total ?? 0;
  const goToPage = (next: number): void => setQueryValue('page', next > 1 ? String(next) : null, 'push');
  const pagination = useTablePagination<Record<string, unknown>>({
    page: currentPage,
    onPageChange: goToPage,
    totalItems: total,
    pageSize,
    align: 'end',
    label
  });
  return { currentPage, pageSize, total, showPagination: total > pageSize, pagination, goToPage };
}
