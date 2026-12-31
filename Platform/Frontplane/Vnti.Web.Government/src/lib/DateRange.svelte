<script lang="ts">
	// OP item 1: the From/To pickers of a list page, with the rules checked under each field.
	import DateRangeFields from '@vnti/ui/date-range.svelte';
	import type { RangeErrors } from '@vnti/ui/date-range';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';

	let { range, future = false, labels }: { future?: boolean; labels?: { from: string; to: string }; range: { from: string; to: string; today: string; errors: RangeErrors } } = $props();
	const { t } = $derived(i18n(page.data.locale));
</script>

<DateRangeFields
	from={range.from}
	to={range.to}
	today={range.today}
	errors={range.errors}
	{future}
	locale={page.data.locale}
	labels={{ from: labels?.from ?? t('ui.range.from'), to: labels?.to ?? t('ui.range.to'), message: (p) => t(`ui.range.${p}`) }} />
