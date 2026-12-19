<script lang="ts">
	// OP item 30: the expected path of the workflow as a row of step icons (AMAN's default flow bar).
	import { ChevronRight } from '@lucide/svelte';
	import { defaultPath, type Step } from '#lib/workflow.js';
	import { activityIcons, icons, type Catalogue } from './types.js';

	let { steps, catalogue, locale, t }: { steps: Step[]; catalogue: Catalogue; locale: 'en' | 'ar'; t: (key: string, params?: Record<string, string | number>) => string } = $props();
	const path = $derived(defaultPath(steps));

	function view(step: Step) {
		if (step.type === 'activity' && step.activity) {
			const builtIn = catalogue.activities.find((a) => a.code === step.activity);
			const own = catalogue.countryActivities?.find((a) => a.code === step.activity);
			return { Icon: activityIcons[(own ?? builtIn)?.icon ?? 'activity'] ?? activityIcons.activity, label: step.name ?? (own ?? builtIn)?.name[locale] ?? step.id, colour: own?.colour };
		}
		const d = catalogue.stepTypes.find((x) => x.code === step.type);
		return { Icon: icons[d?.icon ?? 'activity'] ?? icons.activity, label: step.name ?? d?.name[locale] ?? step.id, colour: undefined };
	}
</script>

{#if path.length > 1}
	<div class="flex items-center gap-1 overflow-x-auto rounded-lg border bg-card px-3 py-2" aria-label={t('des.defaultFlow')}>
		<span class="me-2 shrink-0 text-xs font-semibold text-muted-foreground">{t('des.defaultFlow')}</span>
		{#each path as step, i (step.id)}
			{@const v = view(step)}
			{#if i > 0}<ChevronRight class="size-3.5 shrink-0 text-muted-foreground rtl:rotate-180" />{/if}
			<span class="flex shrink-0 items-center gap-1.5 rounded-full border px-2 py-1 text-xs" title={step.id}>
				<span class="grid size-5 place-items-center rounded-full {v.colour ? 'text-white' : 'bg-muted text-foreground'}" style={v.colour ? `background:${v.colour}` : undefined}><v.Icon class="size-3" /></span>
				<span class="max-w-32 truncate">{v.label}</span>
			</span>
		{/each}
	</div>
{/if}
