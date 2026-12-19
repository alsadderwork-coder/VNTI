import type { opEn } from './op.en.js';

export const opAr = {
	'apps.claimNext': 'استلام الطلب التالي',
	'apps.claimNext.none': 'لا يوجد طلب غير مستلم بانتظارك.',
	'apps.views': 'طرق العرض',
	'apps.view.all': 'الكل',
	'apps.view.mine': 'طلباتي',
	'apps.view.unclaimed': 'غير مستلمة',
	'apps.risk': 'المخاطر',
	'apps.search.number': 'رقم الطلب',
	'apps.search.passport': 'رقم الجواز',
	'apps.search.name': 'الاسم',
	'apps.search.nameHint': 'الاسم الكامل أو اسم العائلة بالضبط. يُسجَّل كل بحث.',
	'apps.filter.overdue': 'المتأخرة فقط',
	'apps.filter.expedited': 'المستعجلة أو ذات أولوية المسافر فقط',
	'audit.when': 'الوقت',
	'audit.who': 'المستخدم',
	'audit.action': 'الإجراء',
	'audit.target': 'السجل',
	'audit.outcome': 'النتيجة',
	'audit.reason': 'التفاصيل',
	'audit.none': 'لا توجد قيود في هذه الفترة.'
} satisfies Record<keyof typeof opEn, string>;
