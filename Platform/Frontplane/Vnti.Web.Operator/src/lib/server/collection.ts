/** Ahmad 22 Dec 2026: the Settlement page exists only while the operator collects fees (VNTI_PAYMENT_COLLECTION=operator). */
export const operatorCollects = () => (process.env.VNTI_PAYMENT_COLLECTION ?? 'country').trim().toLowerCase() === 'operator';
