<script lang="ts">
	import { enhance } from '@vnti/ui/enhance';
	import { goto, invalidateAll } from '$app/navigation';
	import { page } from '$app/state';
	import { onMount, tick, untrack } from 'svelte';
	import { toast } from 'svelte-sonner';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Select from '@vnti/ui/select.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { Plane, Ship, Car, Luggage, CircleCheck, TriangleAlert, LoaderCircle } from '@lucide/svelte';
	import { alpha2Of } from '@vnti/ui/countries';
	import { countryName } from '@vnti/ui/i18n';
	import { pick } from '@vnti/ui/content-languages';
	import { i18n } from '#lib/i18n.js';
	import { confirmForMs, isConfirming, openPayment } from '#lib/paid.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, country, f } = $derived(i18n(data.locale));
	const name = $derived(countryName(data.locale));
	// The payment page returned with the checkout that was just paid; stop waiting for its confirmation after a while.
	let gaveUp = $state(false);
	$effect(() => {
		if (!page.url.searchParams.has('paid')) return;
		const timer = setTimeout(() => (gaveUp = true), confirmForMs);
		return () => clearTimeout(timer);
	});
	const confirming = (checkoutUrl: string | null) => !gaveUp && isConfirming(page.url.searchParams.get('paid'), checkoutUrl);
	// ADR-087: the trip was added and waits for its entry right. Go to the payment page of the country, also when the
	// country was slow to open it: then the page looks again every few seconds and goes there once it is ready.
	const slowCheckout = $derived(form?.added && form.waiting && !form.checkout ? (data.trips.find((trip) => trip.status === 'waitingEntryRight' && trip.entryRight?.status === 'payment-required')?.entryRight?.checkoutUrl ?? null) : null);
	$effect(() => {
		const checkout = form?.checkout ?? slowCheckout;
		if (checkout && !isConfirming(page.url.searchParams.get('paid'), checkout)) openPayment(checkout);
	});
	const today = new Date().toISOString().slice(0, 10);
	// ADR-063: the form follows the chosen authorisation: its destination's purposes, window and longest stay.
	let draftId = $state(untrack(() => data.options.find((o) => o.draftId === data.chosenDraft)?.draftId ?? data.options[0]?.draftId ?? ''));
	const option = $derived(data.options.find((o) => o.draftId === draftId) ?? data.options[0]);
	let tzOffset = $state('0');
	// ADR-093: the trip is asked for with the passport of the approval, which must last until the arrival.
	let arrival = $state('');
	const passport = $derived(option?.passport ?? null);
	let confirmed = $state(false);
	let noPhoto = $state(false);
	const expiresBefore = $derived(!!passport && !!arrival && passport.expiresOn < arrival);
	/** No officer decided before the day of arrival: said as such, never as a refusal. */
	const unanswered = (trip: (typeof data.trips)[number]) => trip.status === 'checking' && trip.arrivalDate < today;
	// Ahmad 23 December 2026: the departure is within the destination's window (7 days unless the country changed it).
	const windowHours = $derived(option?.windowHours ?? 168);
	const windowText = $derived(windowHours % 24 ? t('trips.windowHours', { count: windowHours }) : t('trips.windowDays', { count: windowHours / 24 }));
	let opened = $state(0);
	// The day in the traveller's own calendar.
	const local = (at: number) => new Date(at - Number(tzOffset) * 60_000).toISOString().slice(0, 10);
	const icons = { air: Plane, sea: Ship, land: Car } as const;
	const checking = $derived(data.trips.some((trip) => (trip.status === 'checking' && !unanswered(trip)) || trip.status === 'waitingEntryRight'));
	const waitingHere = $derived(data.trips.some((trip) => trip.status === 'waitingEntryRight' && trip.draftId === option?.draftId));
	const entryLabel = (typeCode: string, offerDraft: string) => pick(data.options.find((o) => o.draftId === offerDraft)?.entryTypes?.find((e) => e.code === typeCode)?.label ?? {}, data.locale) ?? typeCode;
	const known = new Set([
		'not-authorised', 'requires-relink', 'not-yet-valid', 'expires-before-arrival', 'entries-used', 'profile-not-active', 'document-replaced',
		'document-expired', 'approval-suspended', 'approval-revoked', 'fines-unpaid', 'identity-evidence-expired', 'card-cancelled', 'issuer-unavailable', 'issuer-failed', 'issuer-review',
		'assessment-not-satisfied', 'check-not-passed', 'check-unavailable', 'stay-too-long', 'officer-action-needed', 'entry-right-refused', 'entry-right-late'
	]);
	const reason = (code: string) => t((known.has(code) ? `trips.reason.${code}` : 'trips.reason.other') as Parameters<typeof t>[0]);

	// While a destination is still checking, or a trip waits for its entry right, look again every few seconds.
	onMount(() => {
		tzOffset = String(new Date().getTimezoneOffset());
		opened = Date.now();
		resume();
		const timer = setInterval(() => checking && invalidateAll(), 5000);
		return () => clearInterval(timer);
	});

	// ADR-087: details first, then the identity check on the provider's page. The typed details wait in this browser tab
	// until the traveller comes back, and the trip is then sent without another button.
	const kept = 'vnti-trip';
	let tripForm = $state<HTMLFormElement>();
	function keep() {
		if (!tripForm) return;
		const values = [...new FormData(tripForm)].filter(([name, value]) => typeof value === 'string' && name !== 'faceToken');
		sessionStorage.setItem(kept, JSON.stringify(Object.fromEntries(values)));
	}
	async function resume() {
		const saved = sessionStorage.getItem(kept);
		sessionStorage.removeItem(kept);
		await tick();
		if (!saved || !tripForm) return;
		const values: Record<string, string> = JSON.parse(saved);
		if (values.draftId !== draftId) return;
		for (const [name, value] of Object.entries(values)) {
			const control = tripForm.elements.namedItem(name);
			if (control instanceof RadioNodeList || control instanceof HTMLInputElement || control instanceof HTMLSelectElement) {
				if (control instanceof HTMLInputElement && control.type === 'checkbox') control.checked = value === 'on';
				else if (control instanceof HTMLInputElement && control.type === 'radio') control.checked = control.value === value;
				else control.value = value;
			}
		}
		arrival = values.arrivalDate ?? '';
		confirmed = values.passportConfirmed === 'on';
		await tick();
		if (data.capture) tripForm.requestSubmit();
	}
	// The check did not pass: the reference is used up, so the page asks for a new check with the details still filled in.
	async function checkAgain(problem: string) {
		keep();
		toast.error(problem);
		await goto(`/trips?draft=${encodeURIComponent(draftId)}`, { replaceState: true, invalidateAll: true });
		await resume();
	}

	$effect(() => {
		if (form?.added) {
			toast.success(t(form.waiting ? 'trips.addedWaiting' : 'trips.added'));
			// The capture reference was used by this trip; the next trip needs its own check.
			if (data.capture && !form.waiting) goto('/trips', { replaceState: true, invalidateAll: true });
		}
		if (form?.removed) toast.success(t('trips.removed'));
	});
</script>

<div class="grid gap-4">
	<PageHeader title={t('trips.title')} subtitle={t('trips.lead')} icon={Luggage} />

	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}

	<div class="grid gap-4 lg:grid-cols-[minmax(0,1fr)_26rem]">
		<section class="grid content-start gap-3" aria-label={t('trips.title')}>
			{#each data.trips as trip, i (trip.id)}
				{@const Icon = icons[trip.mode] ?? Plane}
				<Card class="animate-enter" style={`animation-delay:${i * 40}ms`}>
					<CardContent class="grid gap-3">
						<div class="flex flex-wrap items-start gap-3">
							<span class="flex size-10 shrink-0 items-center justify-center rounded-lg bg-primary/10 text-primary"><Icon class="size-5" /></span>
							<div class="min-w-0 flex-1">
								<p class="font-semibold">{country(trip.destination)}{trip.serviceNumber ? ` · ${trip.serviceNumber}` : ''}{trip.carrier ? ` · ${trip.carrier}` : ''}</p>
								<p class="text-sm text-muted-foreground">{trip.departureDate ? `${t('trips.departing', { when: f.date(trip.departureDate) })} · ` : ''}{t('trips.arriving', { when: f.date(trip.arrivalDate) })}{trip.applicationNumber ? ` · ${trip.applicationNumber}` : ''}</p>
								{#if trip.stayDays}<p class="text-xs text-muted-foreground">{t('trips.stayFor', { days: trip.stayDays })}</p>{/if}
							</div>
							{#if trip.status === 'clear'}
								<Badge variant="success"><CircleCheck class="size-3.5" />{t('trips.status.clear')}</Badge>
							{:else if trip.status === 'actionNeeded'}
								<Badge variant="destructive"><TriangleAlert class="size-3.5" />{t('trips.status.actionNeeded')}</Badge>
							{:else if trip.status === 'waitingEntryRight'}
								<Badge variant="secondary">{t('trips.status.waitingEntryRight')}</Badge>
							{:else if unanswered(trip)}
								<Badge variant="outline">{t('trips.status.noAnswer')}</Badge>
							{:else}
								<Badge variant="outline"><LoaderCircle class="size-3.5 animate-spin" />{t('trips.status.checking')}</Badge>
							{/if}
						</div>
						{#if trip.status === 'clear'}
							<p class="text-sm text-muted-foreground">{t('trips.clearNote')}</p>
						{:else if unanswered(trip)}
							<p class="text-sm text-muted-foreground">{t('trips.noAnswerNote')}</p>
						{:else if trip.status === 'actionNeeded'}
							<ul class="grid gap-1 text-sm">
								{#each trip.reasons.length ? trip.reasons : ['other'] as code (code)}<li class="flex gap-2"><TriangleAlert class="mt-0.5 size-4 shrink-0 text-destructive" />{reason(code)}</li>{/each}
							</ul>
						{:else if trip.status === 'waitingEntryRight' && trip.entryRight}
							{@const right = trip.entryRight}
							{@const paying = confirming(right.checkoutUrl)}
							<!-- ADR-087: the identity check passed; the entry right is paid here, and the trip goes for clearance by itself. -->
							<div class="grid gap-2 text-sm">
								<p class="font-medium">{entryLabel(right.typeCode, trip.draftId)} · {right.status === 'payment-required' && paying ? t('pay.confirming') : t(`trips.entry.status.${right.status}` as Parameters<typeof t>[0])}</p>
								{#if right.status === 'payment-required' && right.checkoutUrl && !paying}
									<p class="text-muted-foreground">{t('trips.waiting.pay')}</p>
									<Button size="sm" class="w-fit" href={right.checkoutUrl}>{t('trips.entry.pay')}</Button>
									<p class="text-xs text-muted-foreground">{t('trips.entry.noRefund')}</p>
								{:else if right.status !== 'requested'}
									<p class="text-muted-foreground" role="status">{t('trips.entry.wait')}</p>
								{/if}
							</div>
						{/if}
						<div class="flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground">
							<span>{trip.checkedAt ? t('trips.checkedAt', { when: f.dateTime(trip.checkedAt) }) : ''}</span>
							<form method="POST" action="?/remove" use:enhance>
								<input type="hidden" name="id" value={trip.id} />
								<Button type="submit" variant="ghost" size="sm">{t('trips.remove')}</Button>
							</form>
						</div>
					</CardContent>
				</Card>
			{:else}
				<EmptyState title={t('trips.empty')} description={t('trips.emptyHint')} icon={Luggage} />
			{/each}
		</section>

		<Card class="self-start">
			<CardHeader><CardTitle>{t('trips.add')}</CardTitle></CardHeader>
			<CardContent class="grid gap-4">
				{#if data.options.length === 0}
					<p class="text-sm text-muted-foreground">{t('trips.noGranted')}</p>
				{:else}
					<p class="text-sm text-muted-foreground">{t('trips.window', { window: windowText })}</p>
					<Label>{t('trips.application')}
						<Select required bind:value={draftId}>
							{#each data.options as o (o.draftId)}<option value={o.draftId}>{country(o.destination)} · {o.applicationNumber ?? ''}</option>{/each}
						</Select>
					</Label>
					<!-- ADR-074: the destination's entry right (its own visa, through its eVisa system) when the traveller's nationality needs one. -->
					{#if option?.entryTypes?.length && option.entryRights?.length}
						<div class="grid gap-3 rounded-xl border p-3 text-sm">
							<div class="font-medium">{t('trips.entry.title', { country: country(option.destination) })}</div>
							{#each option.entryRights ?? [] as r (r.id)}
								<div class="flex flex-wrap items-center gap-2">
									<Badge variant={r.status === 'issued' ? 'success' : r.status === 'refused' ? 'destructive' : 'secondary'}>{t(`trips.entry.status.${r.status}` as Parameters<typeof t>[0])}</Badge>
									<span>{pick(option.entryTypes.find((e) => e.code === r.typeCode)?.label ?? {}, data.locale) ?? r.typeCode}</span>
									{#if r.number}<span class="font-mono text-xs" dir="ltr">{r.number}</span>{/if}
									{#if r.status === 'issued'}
										<span class="text-xs text-muted-foreground">{r.entriesAllowed ? t('trips.entry.left', { left: r.entriesAllowed - r.entriesUsed, of: r.entriesAllowed }) : t('trips.entry.unlimited')}{#if r.validUntil} · {t('trips.entry.until', { when: f.date(r.validUntil) })}{/if}</span>
									{/if}
									{#if r.reason && r.status === 'refused'}<span class="text-xs text-muted-foreground">{r.reason}</span>{/if}
								</div>
							{/each}
						</div>
					{/if}
					{#if passport?.replaced}
						<Alert variant="destructive">{t('trips.passport.replaced')} <a class="font-medium underline" href="/applications">{t('trips.passport.toApplications')}</a></Alert>
					{:else if waitingHere}
						<Alert>{t('trips.waiting.other')}</Alert>
					{:else if data.captureEnabled && !data.capture}
						<!-- A full post: the server sends the traveller to the provider's page, which comes back here. -->
						<form method="POST" action="?/identity" class="grid gap-4" bind:this={tripForm} onsubmit={keep}>
							{@render details()}
							<p class="text-sm text-muted-foreground">{t('trips.identityHosted')}</p>
							<Button type="submit" disabled={expiresBefore}>{t('trips.identityStart')}</Button>
							<p class="text-xs text-muted-foreground">{t('trips.identityNote')}</p>
						</form>
					{:else}
						<!-- The address keeps the check's reference: a mistake in a detail does not cost the traveller a second check. -->
						<form method="POST" action={data.capture ? `?/add&draft=${encodeURIComponent(draftId)}&capture=${encodeURIComponent(data.capture)}` : '?/add'} class="grid gap-4" bind:this={tripForm} use:enhance={() => ({ update, result }) => update({ reset: result.type === 'success' }).then(() => (result.type === 'failure' && result.data?.newSelfie && data.capture ? checkAgain(String(result.data.error)) : undefined))}>
							{@render details()}
							{#if data.capture}
								<input type="hidden" name="faceToken" value={data.capture} />
								<Alert>{t('trips.identityCaptured')}</Alert>
							{:else}
								<Label>{t('trips.faceToken')}<Input name="faceToken" required placeholder={t('profile.identity.faceTokenPlaceholder')} /></Label>
								<p class="text-xs text-muted-foreground">{t('trips.identityNote')}</p>
							{/if}
							<Button type="submit" disabled={expiresBefore}>{t('trips.submit')}</Button>
							<p class="text-xs text-muted-foreground">{t('trips.noAnswerNote')}</p>
						</form>
					{/if}
				{/if}
			</CardContent>
		</Card>
	</div>
</div>

<!-- The trip's details, the same before and after the identity check. -->
{#snippet details()}
	<input type="hidden" name="draftId" value={draftId} />
	{#if option?.entryTypes?.length && !option.entryRightReady}
		<!-- ADR-074, ADR-087: chosen with the details, paid only after the identity check. -->
		<fieldset class="grid gap-2 text-sm">
			<legend class="mb-1 font-medium">{t('trips.entry.title', { country: country(option.destination) })}</legend>
			<p class="text-muted-foreground">{t('trips.entry.needed')}</p>
			{#each option.entryTypes as e (e.code)}
				<label class="flex items-start gap-2 rounded-lg border p-2">
					<input type="radio" name="entryType" value={e.code} required class="mt-1" />
					<span class="grid gap-0.5">
						<span class="font-medium">{pick(e.label, data.locale) ?? e.code} · {f.money(e.fee, e.currency)}</span>
						<span class="text-xs text-muted-foreground">{e.entries ? t('trips.entry.entries', { count: e.entries }) : t('trips.entry.unlimited')} · {t('trips.entry.stay', { days: e.stayDays })} · {e.validDays ? t('trips.entry.validDays', { days: e.validDays }) : t('trips.entry.untilCard')}</span>
					</span>
				</label>
			{/each}
			<p class="text-xs text-muted-foreground">{t('trips.entry.noRefund')}</p>
		</fieldset>
	{/if}
	<!-- Two in a row where the card is wide enough for them, else under each other. -->
	<div class="grid grid-cols-[repeat(auto-fit,minmax(min(100%,9.5rem),1fr))] items-end gap-4">
		<Label>{t('trips.purpose')}
			<Select name="purpose" required>
				<option value="" disabled selected>{t('trips.purposeChoose')}</option>
				{#each option?.purposes ?? [] as p (p.code)}<option value={p.code}>{pick(p.label, data.locale) ?? p.code}</option>{/each}
			</Select>
		</Label>
		<Label>{t('trips.mode')}
			<Select name="mode" required>
				<option value="air">{t('trips.mode.air')}</option>
				<option value="sea">{t('trips.mode.sea')}</option>
				<option value="land">{t('trips.mode.land')}</option>
			</Select>
		</Label>
	</div>
	<div class="grid grid-cols-[repeat(auto-fit,minmax(min(100%,9.5rem),1fr))] items-end gap-4">
		<Label>{t('trips.departure')}<Input type="date" name="departureDate" required min={opened ? local(opened) : undefined} max={opened ? local(opened + windowHours * 3_600_000) : undefined} /></Label>
		<Label>{t('trips.arrival')}<Input type="date" name="arrivalDate" min={opened ? local(opened) : undefined} required bind:value={arrival} /></Label>
	</div>
	<Label>{t('trips.stay')}<Input type="number" name="stayDays" min={1} max={option?.maxStayDays || 365} required inputmode="numeric" /></Label>
	<Label>{t('trips.service')}<Input name="serviceNumber" maxlength={12} autocomplete="off" dir="ltr" /></Label>
	<Label>{t('trips.booking')}<Input name="bookingReference" maxlength={12} autocomplete="off" dir="ltr" /></Label>
	{#if passport}
		<!-- ADR-093, ADR-097: filled in and locked, as one card; the trip is asked for with this passport and no other. -->
		<section aria-labelledby="trip-passport" class={['overflow-hidden rounded-xl border text-sm', expiresBefore ? 'border-destructive' : confirmed && 'border-primary']}>
			<div class="flex items-center justify-between gap-3 bg-[#0d2b5e] px-4 py-3 text-white">
				<h3 id="trip-passport" class="font-semibold">{t('trips.passport.title')}</h3>
				<span class="font-medium">{name(alpha2Of(passport.issuingCountry) ?? passport.issuingCountry)}</span>
			</div>
			<div class="flex gap-4 p-4">
				{#if !noPhoto}<img src="/files/photos/passport" alt={t('profile.photos.passport')} class="h-24 w-19 shrink-0 rounded-lg bg-muted object-cover" onerror={() => (noPhoto = true)} />{/if}
				<dl class="grid min-w-0 flex-1 content-start gap-2">
					<div><dt class="text-xs text-muted-foreground">{t('field.passportName')}</dt><dd class="font-semibold break-words"><bdi>{passport.fullName}</bdi></dd></div>
					<div class="flex flex-wrap gap-x-5 gap-y-2">
						<div><dt class="text-xs text-muted-foreground">{t('trips.passport.number')}</dt><dd class="font-semibold"><bdi dir="ltr">{passport.number}</bdi></dd></div>
						<div><dt class="text-xs text-muted-foreground">{t('trips.passport.expires')}</dt><dd class="font-semibold">{f.date(passport.expiresOn)}</dd></div>
					</div>
				</dl>
			</div>
			{#if expiresBefore}
				<div class="px-4 pb-4"><Alert variant="destructive">{t('trips.passport.expiresBefore', { when: f.date(passport.expiresOn) })}</Alert></div>
			{:else}
				<label class={['flex items-start gap-3 border-t px-4 py-3', confirmed && 'bg-primary/10']}><input type="checkbox" name="passportConfirmed" required bind:checked={confirmed} class="mt-0.5 size-5 shrink-0" /><span>{t('trips.passport.confirm')}</span></label>
			{/if}
			<div class="border-t px-4 py-3"><a class="font-medium text-primary hover:underline" href="/profile">{t(expiresBefore ? 'trips.passport.update' : 'trips.passport.changed')}</a></div>
		</section>
	{/if}
{/snippet}
