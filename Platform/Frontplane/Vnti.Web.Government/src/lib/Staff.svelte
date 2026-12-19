<script lang="ts">
	// OP item 8: a staff member by display name, email on hover; never the account id when the name is known.
	import type { StaffRef } from '#lib/types.js';

	let { who, id, people }: { who?: StaffRef | null; id?: string | null; people?: Record<string, StaffRef> | null } = $props();
	const ref = $derived(who ?? (id ? (people?.[id] ?? { id, name: id, email: null }) : null));
</script>

{#if ref}<span title={ref.email ?? undefined} class={ref.email ? 'underline decoration-dotted underline-offset-2' : undefined}>{ref.name}</span>{/if}
