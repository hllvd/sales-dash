export const FEATURE_FLAGS = {
  IMPORT_WIZARD: 'import_wizard',
  CREATE_CONTRACT: 'create_contract',
} as const;

export type FeatureFlagKey = (typeof FEATURE_FLAGS)[keyof typeof FEATURE_FLAGS] | string;

export interface KnownFeatureFlagDefinition {
  key: string;
  name: string;
  description: string;
}

export const KNOWN_FEATURE_FLAGS: KnownFeatureFlagDefinition[] = [
  {
    key: FEATURE_FLAGS.IMPORT_WIZARD,
    name: 'Assistente de Importação',
    description: 'Habilita o menu e a rota #/import-wizard para usuários não-SuperAdmin.',
  },
  {
    key: FEATURE_FLAGS.CREATE_CONTRACT,
    name: 'Criar Contrato',
    description: 'Habilita os botões de criação de contrato em #/contracts para usuários não-SuperAdmin.',
  },
];
