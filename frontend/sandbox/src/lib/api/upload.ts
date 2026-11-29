import { apiRequest } from '@/lib/api/client';

/** 安装或升级上传选项。 */
export interface PackageUploadOptions {
  approve?: boolean;
  allowUnsigned?: boolean;
  overrideReservedIdentity?: boolean;
  confirmSystem?: boolean;
  allowDowngrade?: boolean;
}

/** 只把显式 true 的布尔选项写进查询串。 */
function packageQuery(options: PackageUploadOptions): string {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(options)) {
    if (value === true) params.set(key, 'true');
  }
  const text = params.toString();
  return text.length > 0 ? '?' + text : '';
}

/**
 * 上传安装或升级用的插件包
 *
 * 请求体是二进制包，超时放宽到 10 分钟；服务端在响应里给出受理结果或 409 拒绝。
 *
 * @param file 插件包文件
 * @param kind 安装或升级
 * @param options 特权选项
 * @param signal 中止信号，取消只中止上传
 * @returns 服务端响应
 */
export function uploadPackage(
  file: File,
  kind: 'install' | 'upgrade',
  options: PackageUploadOptions,
  signal?: AbortSignal
): Promise<unknown> {
  const path = kind === 'install' ? 'plugins' + packageQuery(options) : 'plugins/upgrade' + packageQuery(options);
  return apiRequest(path, {
    method: 'POST',
    body: file,
    contentType: 'application/octet-stream',
    timeoutMs: 10 * 60_000,
    signal
  });
}
