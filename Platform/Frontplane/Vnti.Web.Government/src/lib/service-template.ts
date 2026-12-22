// OP item 31: the guided "New service" form builds the service definition here, so no one edits raw JSON.
// The unit test NewServiceTemplateTests (Vnti.UnitTests/Catalogue) validates the same shape on the server side.

export type NewServiceInput = {
	description: string;
	currency: string;
	validityDays: number;
	maxStayDays: number;
	/** 0 = multiple entries without a limit. */
	maxEntries: number;
	firstApproval: 'none' | 'accepted' | 'required';
};

/**
 * A service with no questions or rules and a workflow of one officer review. It charges nothing at application
 * (ADR-074 as amended, 22 December 2026): the currency is that of the entry types the country may sell at trip time.
 */
export function newServiceDefinition(input: NewServiceInput): Record<string, unknown> {
	return {
		description: input.description,
		currency: input.currency.toUpperCase(),
		fees: [],
		questions: [],
		validityDays: input.validityDays,
		maxStayDays: input.maxStayDays,
		expediteAvailable: false,
		rules: [],
		workflow: {
			steps: [
				{ id: 'review', type: 'humanTask', name: 'Officer review', role: 'officer', next: 'end' },
				{ id: 'end', type: 'end', name: 'End' }
			]
		},
		firstApproval: input.firstApproval,
		maxEntries: input.maxEntries > 0 ? input.maxEntries : null,
		paymentRequired: false
	};
}

/** Settings copied from an existing service: only the fields the guided form shows are replaced. */
export function copyServiceDefinition(source: Record<string, unknown>, input: NewServiceInput): Record<string, unknown> {
	return {
		...source,
		description: input.description,
		currency: input.currency.toUpperCase(),
		validityDays: input.validityDays,
		maxStayDays: input.maxStayDays,
		firstApproval: input.firstApproval,
		maxEntries: input.maxEntries > 0 ? input.maxEntries : null,
		// A copy of an older service drops any application fee it had.
		fees: [],
		paymentRequired: false,
		feeDue: source.feeDue === 'workflow' ? undefined : source.feeDue,
		expediteAvailable: false
	};
}
