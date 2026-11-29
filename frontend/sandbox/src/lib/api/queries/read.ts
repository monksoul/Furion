import type { ZodType } from 'zod';
import { apiRequest } from '@/lib/api/client';
import { ApiError } from '@/lib/errors';

/**
 * 读取一个端点并按 schema 解析响应。
 *
 * 解析失败按契约不符处理，错误详情只保留出问题的字段路径。
 *
 * @param schema 响应的 Zod schema
 * @param path 相对管理前缀的路径
 * @param anonymous 是否以匿名身份请求
 * @returns 解析后的响应
 */
export async function read<T>(schema: ZodType<T>, path: string, anonymous = false): Promise<T> {
  const parsed = schema.safeParse(await apiRequest<unknown>(path, { anonymous }));
  if (!parsed.success) {
    throw new ApiError({
      status: 0,
      code: 'console.schema_mismatch',
      message: 'The server response does not match the console contract: ' + parsed.error.issues.map((issue) => issue.path.join('.')).join(', '),
      kind: 'schema',
      details: parsed.error.issues.map((issue) => issue.path.join('.'))
    });
  }
  return parsed.data;
}
