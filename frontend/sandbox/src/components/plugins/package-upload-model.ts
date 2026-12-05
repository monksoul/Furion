import { z } from 'zod';
import { PackageFileSchema } from '@/lib/plugins/package-file';

/** 插件包上传表单校验 */
export const PackageUploadSchema = z.object({
  file: PackageFileSchema,
  allowUnsigned: z.boolean(),
  confirmSystem: z.boolean(),
  allowDowngrade: z.boolean(),
});

/** 插件包上传表单值 */
export type PackageUploadValues = z.infer<typeof PackageUploadSchema>;
