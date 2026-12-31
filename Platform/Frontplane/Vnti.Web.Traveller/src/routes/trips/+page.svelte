<!-- ADR-098 (Ahmad 31 December 2026): the trips only, coming and past; a new one is asked for on its own page. -->
<script lang="ts">
	import { invalidateAll, replaceState } from '$app/navigation';
	import { page } from '$app/state';
	import { onMount } from 'svelte';
	import { toast } from 'svelte-sonner';
	import Card from '@vnti/ui/card.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Tabs from '@vnti/ui/tabs.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { Plane, Ship, Car, Luggage, Plus, CircleCheck, TriangleAlert, LoaderCircle } from '@lucide/svelte';
	import { pick } from '@vnti/ui/content-languages';
	import RemoveButton from '#lib/ui/RemoveButton.svelte';
	import { i18n } from '#lib/i18n.js';
	import { confirmForMs, isConfirming, openPayment } from '#lib/paid.js';
	import { sortTrips, staysUntil } from '#lib/trips.js';
	import type { TripView } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, n, country, f } = $derived(i18n(data.locale));
	// The payment page returned with the checkout that was just paid; stop waiting for its confirmation after a while.
	let gaveUp = $state(false);
	$effect(() => {
		if (!page.url.searchParams.has('paid')) return;
		const timer = setTimeout(() => (gaveUp = true), confirmForMs);
		return () => clearTimeout(timer);
	});
	const confirming = (checkoutUrl: string | null) => !gaveUp && isConfirming(page.url.searchParams.get('paid'), checkoutUrl);
	// ADR-087: the trip was added and its entry right has no payment page yet (?pay=<trip>): look again every few seconds
	// and go there once, when the country has opened it.
	$effect(() => {
		const waits = page.url.searchParams.get('pay');
		const checkout = waits ? data.trips.find((trip) => trip.id === waits)?.entryRight?.checkoutUrl : null;
		if (!checkout) return;
		const url = new URL(page.url.href);
		url.searchParams.delete('pay');
		replaceState(url, page.state);
		openPayment(checkout);
	});

	// The day in the traveller's own calendar, once the browser says where they are.
	let today = $state(new Date().toISOString().slice(0, 10));
	const sorted = $derived(sortTrips(data.trips, today));
	let tab = $state('upcoming');
	const shown = $derived(tab === 'past' ? sorted.past : sorted.upcoming);
	/** No officer decided before the day of arrival: said as such, never as a refusal. */
	const unanswered = (trip: TripView) => trip.status === 'checking' && trip.arrivalDate < today;
	const checking = $derived(sorted.upcoming.some((trip) => trip.status === 'checking' || trip.status === 'waitingEntryRight'));
	const icons = { air: Plane, sea: Ship, land: Car } as const;
	const purpose = (trip: TripView) => {
		const label = data.options.find((o) => o.draftId === trip.draftId)?.purposes.find((p) => p.code === trip.purpose)?.label;
		return label ? pick(label, data.locale) : null;
	};
	const known = new Set([
		'not-authorised', 'requires-relink', 'not-yet-valid', 'expires-before-arrival', 'entries-used', 'profile-not-active', 'document-replaced',
		'document-expired', 'approval-suspended', 'approval-revoked', 'fines-unpaid', 'identity-evidence-expired', 'card-cancelled', 'issuer-unavailable', 'issuer-failed', 'issuer-review',
		'assessment-not-satisfied', 'check-not-passed', 'check-unavailable', 'stay-too-long', 'officer-action-needed', 'entry-right-refused', 'entry-right-late'
	]);
	const reason = (code: string) => t((known.has(code) ? `trips.reason.${code}` : 'trips.reason.other') as Parameters<typeof t>[0]);

	// While a destination is still checking, or a trip waits for its entry right, look again every few seconds.
	onMount(() => {
		const now = new Date();
		today = new Date(now.getTime() - now.getTimezoneOffset() * 60_000).toISOString().slice(0, 10);
		const timer = setInterval(() => checking && invalidateAll(), 5000);
		return () => clearInterval(timer);
	});
	$effect(() => {
		if (form?.removed) toast.success(t('trips.removed'));
	});
</script>

{#snippet add()}<Button href="/trips/new"><Plus />{t('trips.new')}</Button>{/snippet}

<div class="grid gap-4">
	<PageHeader title={t('trips.title')} icon={Luggage} actions={data.trips.length ? add : undefined} />

	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}

	{#if data.trips.length === 0}
		<EmptyState title={t('trips.empty')} icon={Luggage}>{@render add()}</EmptyState>
	{:else}
		<Tabs bind:value={tab} items={[{ value: 'upcoming', label: t('trips.upcoming') }, { value: 'past', label: t('trips.past') }]} class="max-sm:flex max-sm:w-full max-sm:*:flex-1 max-sm:*:justify-center" />
		<div class="grid gap-3 lg:grid-cols-2">
			{#each shown as trip, i (trip.id)}
				{@const Icon = icons[trip.mode] ?? Plane}
				{@const right = trip.status === 'waitingEntryRight' ? trip.entryRight : null}
				{@const paying = right ? confirming(right.checkoutUrl) : false}
				{@const when = f.days(trip.arrivalDate, staysUntil(trip))}
				<Card class="animate-enter self-start" style={`animation-delay:${i * 40}ms`}>
					<CardContent class="grid gap-3">
						<div class="flex items-start gap-3">
							<span class="flex size-10 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary"><Icon class="size-5" /></span>
							<div class="min-w-0 flex-1">
								<div class="flex flex-wrap items-center justify-between gap-2">
									<h2 class="font-semibold">{country(trip.destination)}</h2>
									{#if trip.status === 'cancelled'}
										<Badge variant="outline">{t('trips.status.cancelled')}</Badge>
									{:else if trip.status === 'clear'}
										<Badge variant="success"><CircleCheck class="size-3.5" />{t('trips.status.clear')}</Badge>
									{:else if trip.status === 'actionNeeded'}
										<Badge variant="destructive"><TriangleAlert class="size-3.5" />{t('trips.status.actionNeeded')}</Badge>
									{:else if right}
										<Badge variant={right.status === 'payment-required' && !paying ? 'warning' : 'secondary'}>{t(right.status === 'payment-required' ? (paying ? 'pay.confirming' : 'trips.status.paymentDue') : 'trips.status.waitingEntryRight')}</Badge>
									{:else if unanswered(trip)}
										<Badge variant="outline">{t('trips.status.noAnswer')}</Badge>
									{:else}
										<Badge variant="outline"><LoaderCircle class="size-3.5 animate-spin" />{t('trips.status.checking')}</Badge>
									{/if}
								</div>
								<div class="flex items-end gap-2">
									<div class="min-w-0 flex-1">
										<p class="mt-1 font-medium">{when}</p>
										<p class="text-sm text-muted-foreground">{[trip.stayDays ? n('trips.days', trip.stayDays) : '', purpose(trip), trip.serviceNumber].filter(Boolean).join(data.locale === 'ar' ? '، ' : ', ')}</p>
									</div>
									{#if tab === 'upcoming'}
										<RemoveButton label={t('trips.cancel')} title={t('trips.cancel.title')} description={`${country(trip.destination)}${data.locale === 'ar' ? '، ' : ', '}${when}`} confirm={t('trips.cancel')} keep={t('trips.cancel.keep')} action="?/remove" hidden={{ id: trip.id }} />
									{/if}
								</div>
							</div>
						</div>
						{#if trip.status === 'actionNeeded'}
							<ul class="grid gap-1 text-sm">
								{#each trip.reasons.length ? trip.reasons : ['other'] as code (code)}<li class="flex gap-2"><TriangleAlert class="mt-0.5 size-4 shrink-0 text-destructive" />{reason(code)}</li>{/each}
							</ul>
						{:else if right?.status === 'payment-required' && right.checkoutUrl && !paying}
							<Button class="w-full" href={right.checkoutUrl}>{t('trips.entry.pay')}</Button>
							<p class="text-xs text-muted-foreground">{t('trips.entry.noRefund')}</p>
						{:else if right && right.status !== 'requested'}
							<p class="text-sm text-muted-foreground" role="status">{t('trips.entry.wait')}</p>
						{/if}
					</CardContent>
				</Card>
			{:else}
				<p class="py-6 text-center text-sm text-muted-foreground lg:col-span-2">{t(tab === 'past' ? 'trips.nonePast' : 'trips.noneUpcoming')}</p>
			{/each}
		</div>
	{/if}
</div>
