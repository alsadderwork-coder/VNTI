/** Ahmad 22 December 2026: the employment statuses of the profile's employer section (Core EmploymentStatuses). */
export const employmentStatuses = ['employed', 'selfEmployed', 'investor', 'unemployed', 'retired', 'student'] as const;
export type EmploymentStatus = (typeof employmentStatuses)[number];

export const isEmploymentStatus = (value: string | null | undefined): value is EmploymentStatus => employmentStatuses.includes(value as EmploymentStatus);

/** Employed, self-employed, or a business owner or investor: the company is named. */
export const namesCompany = (status: string) => status === 'employed' || status === 'selfEmployed' || status === 'investor';

/** Only an employee must give a role. */
export const needsRole = (status: string) => status === 'employed';
