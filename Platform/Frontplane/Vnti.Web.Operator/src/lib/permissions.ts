// ADR-073: the operator roles' permissions (Vnti.Core Permissions.Operator*).
export const P = {
	paymentsRead: 'operator.payments.read',
	settlementManage: 'operator.settlement.manage',
	contentManage: 'operator.content.manage'
} as const;

export const can = (account: { permissions?: string[] } | null | undefined, permission: string) => !!account?.permissions?.includes(permission);
