/**
 * The rule for a traveller's new password, as the home service checks it (PasswordHasher.CheckPolicy) and as the app
 * checks it (FieldRules.NewPassword). ADR-079: 8 characters of four kinds is temporary; the last step before deployment
 * sets the minimum back to 15.
 */
export const minimumPasswordLength = 8;

/** The attributes of a new password field; the message is the one under the field when a kind of character is missing. */
export const passwordRule = (t: (key: string, values?: Record<string, string | number>) => string) => ({
	minlength: minimumPasswordLength,
	maxlength: 128,
	pattern: '(?=.*\\p{Lu})(?=.*\\p{Ll})(?=.*\\p{Nd})(?=.*[^\\p{L}\\p{Nd}\\s]).*',
	title: t('password.kinds')
});
