import type { ZodType } from 'zod';
import { apiRequest } from '@/lib/api/client';
import { ApiError } from '@/lib/errors';

/** 读取端点并用 schema 解析响应 */
export async function read<T>(schema: ZodType<T>, path: string, anonymous = false): Promise<T> {
  const parsed = schema.safeParse(await apiRequest<unknown>(path, { anonymous }));
  if (!parsed.success) {
    throw new ApiError({
      status: 0,
      code: 'console.schema_mismatch',
      message:
        'The server response does not match the console contract: ' +
        parsed.error.issues.map((issue) => issue.path.join('.')).join(', '),
      kind: 'schema',
      details: parsed.error.issues.map((issue) => issue.path.join('.')),
    });
  }
  return parsed.data;
}
