<!--
	ADR-092, ADR-097: the page of a case (or of one of its trips) claims the case when it is opened, whoever opens it, tells
	the service while the person works on it, warns before the claim ends, and lets go of the case when the page is left and
	nothing was done on it. It never reloads the page while the person types.
-->
<script lang="ts">
	import { onMount, untrack } from 'svelte';
	import { toast } from 'svelte-sonner';
	import Alert from '@vnti/ui/alert.svelte';
	import Button from '@vnti/ui/button.svelte';
	import { invalidateAll } from '$app/navigation';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { CaseClaim } from '#lib/types.js';

	let { applicationId, claim }: { applicationId: string; claim: CaseClaim | null | undefined } = $props();
	const { t } = $derived(i18n(page.data.locale));

	const MINUTE = 60_000;
	const WARN = 3 * MINUTE;
	let current = $state(untrack(() => claim));
	let now = $state(Date.now());
	/** The claim ended while the page was open. */
	let lost = $state<'released' | 'taken' | null>(null);
	let edited = false;
	let told = 0;
	let asking = false;
	$effect(() => {
		current = claim;
		if (claim?.state === 'mine') lost = null;
	});

	const left = $derived(current?.state === 'mine' && current.releasedAt ? new Date(current.releasedAt).getTime() - now : null);
	const warning = $derived(left !== null && left > 0 && left < WARN);

	async function ask(what: 'open' | 'activity') {
		if (asking) return;
		asking = true;
		told = Date.now();
		try {
			const response = await fetch(`/applications/${applicationId}/${what}`, { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ edited }) });
			if (!response.ok) return;
			const before = current?.state;
			current = (await response.json()) as CaseClaim;
			now = Date.now();
			if (current.state === 'mine') {
				if (lost) toast.success(t('claim.again'));
				else if (what === 'open' && before !== 'mine') await invalidateAll();
				lost = null;
			} else if (before === 'mine' || lost) lost = current.state === 'other' ? 'taken' : 'released';
		} catch {
			// Offline for a moment: the next movement asks again.
		} finally {
			asking = false;
		}
	}

	function active(typed: boolean) {
		if (typed) edited = true;
		if (warning || Date.now() - told < MINUTE) return;
		if (current?.state === 'mine') void ask('activity');
		// Released while the person was away: theirs again, unless somebody took it.
		else if (lost) void ask('open');
	}

	/** Free for the others at once. The service keeps the claim when something was done, or the case is open in another tab. */
	function leave() {
		if (current?.state !== 'mine' || !current.activeAt || edited) return;
		void fetch(`/applications/${applicationId}/leave`, { method: 'POST', keepalive: true, headers: { 'content-type': 'application/json' }, body: JSON.stringify({ activeAt: current.activeAt }) }).catch(() => {});
	}

	onMount(() => {
		// Opening frees a case this person only looked at before, so it is told for every case.
		void ask('open');
		const clock = setInterval(() => {
			now = Date.now();
			if (current?.state === 'mine' && current.releasedAt && new Date(current.releasedAt).getTime() <= now) {
				current = { state: 'free' };
				lost = 'released';
			}
		}, 5_000);
		return () => {
			clearInterval(clock);
			leave();
		};
	});
</script>

<!-- The browser may keep a page that was left and show it again as it was. -->
<svelte:window onpagehide={leave} onpageshow={(e) => e.persisted && ask('open')} onpointerdown={() => active(false)} onscrollcapture={() => active(false)} onkeydown={() => active(false)} oninput={() => active(true)} />

{#if warning}
	<div role="alert" class="fixed inset-x-3 top-3 z-[60] mx-auto flex max-w-xl flex-wrap items-center gap-3 rounded-xl border border-warning bg-warning-subtle px-4 py-3 shadow-md">
		<p class="min-w-0 flex-1 text-sm font-medium">{t('claim.ends', { minutes: Math.max(1, Math.ceil((left ?? 0) / MINUTE)) })}</p>
		<Button size="sm" onclick={() => ask('activity')}>{t('claim.keep')}</Button>
	</div>
{/if}
{#if lost}<Alert variant="destructive">{lost === 'taken' ? t('claim.taken', { name: current?.holder?.name ?? '' }) : t('claim.released')}</Alert>{/if}
