import { z } from 'zod';

/** 允许为空的文本字段 */
export const NullableText = z.string().nullable();
