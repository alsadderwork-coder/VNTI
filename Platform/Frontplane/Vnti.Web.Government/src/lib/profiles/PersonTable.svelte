<script lang="ts">
	import Table from '@vnti/ui/table.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PersonDetails } from '#lib/types.js';

	/** Current and proposed personal details side by side (ADR-052, citizen profile cases). */
	let { current, proposed }: { current: PersonDetails | null; proposed: PersonDetails | null } = $props();
	const { t } = $derived(i18n(page.data.locale));
	const rows = $derived([[t('prof.current'), current], [t('prof.proposed'), proposed]].filter(([, p]) => p) as [string, PersonDetails][]);
</script>

<Table columns={[t('prof.details'), t('prof.givenNames'), t('prof.surname'), t('prof.dateOfBirth'), t('prof.nationality')]}>
	{#each rows as [label, p] (label)}
		<tr><td class="font-medium">{label}</td><td>{p.givenNames}</td><td>{p.surname}</td><td dir="ltr">{p.dateOfBirth}</td><td>{p.nationality}</td></tr>
	{/each}
</Table>
