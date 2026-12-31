<script lang="ts">
	import { enhance } from '@vnti/ui/enhance';
	import { goto } from '$app/navigation';
	import { onMount, tick, untrack } from 'svelte';
	import { toast } from 'svelte-sonner';
	import Card from '@vnti/ui/card.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Select from '@vnti/ui/select.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import { BookUser, ChevronRight, Luggage } from '@lucide/svelte';
	import { alpha2Of } from '@vnti/ui/countries';
	import { countryName } from '@vnti/ui/i18n';
	import { pick } from '@vnti/ui/content-languages';
	import { i18n } from '#lib/i18n.js';
	import { openPayment } from '#lib/paid.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, country, f } = $derived(i18n(data.locale));
	const name = $derived(countryName(data.locale));
	// ADR-087: the trip was added and waits for its entry right: on to the payment page of the country.
	$effect(() => {
		if (form?.checkout) openPayment(form.checkout);
	});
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
	// The page of the passport has no photo for some passports: the card then does without.
	let photo = $state<HTMLImageElement>();
	$effect(() => {
		const image = photo;
		if (!image) return;
		const gone = () => (noPhoto = true);
		if (image.complete && image.naturalWidth === 0) gone();
		image.addEventListener('error', gone);
		return () => image.removeEventListener('error', gone);
	});
	// Ahmad 23 December 2026: the departure is within the destination's window (7 days unless the country changed it).
	const windowHours = $derived(option?.windowHours ?? 168);
	let opened = $state(0);
	// The day in the traveller's own calendar.
	const local = (at: number) => new Date(at - Number(tzOffset) * 60_000).toISOString().slice(0, 10);
	const waitingHere = $derived(data.trips.some((trip) => trip.status === 'waitingEntryRight' && trip.draftId === option?.draftId));

	onMount(() => {
		tzOffset = String(new Date().getTimezoneOffset());
		opened = Date.now();
		resume();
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
		await goto(`/trips/new?draft=${encodeURIComponent(draftId)}`, { replaceState: true, invalidateAll: true });
		await resume();
	}
</script>

<!-- ADR-098 (Ahmad 31 December 2026): the clearance of one trip on its own page; afterwards the list of trips opens. -->
<div class="grid gap-4">
	<PageHeader title={t('trips.new')} icon={Luggage} backHref="/trips" backLabel={t('trips.back')} />

	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}

	<Card class="mx-auto w-full max-w-2xl">
		<CardContent class="grid gap-4">
			{#if data.options.length === 0}
				<p class="text-sm text-muted-foreground">{t('trips.noGranted')}</p>
			{:else}
				<Label>{t('trips.application')}
					<Select required bind:value={draftId}>
						{#each data.options as o (o.draftId)}<option value={o.draftId}>{country(o.destination)}</option>{/each}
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
									<span class="text-xs text-muted-foreground">{r.entriesAllowed ? t('trips.entry.left', { left: r.entriesAllowed - r.entriesUsed, of: r.entriesAllowed }) : t('trips.entry.unlimited')}{#if r.validUntil} · {t('trips.entry.until', { when: f.endDate(r.validUntil) })}{/if}</span>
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
						<Button type="submit" size="lg" disabled={expiresBefore}>{t('trips.submit')}</Button>
					</form>
				{:else}
					<!-- The address keeps the check's reference: a mistake in a detail does not cost the traveller a second check. -->
					<form method="POST" action={data.capture ? `?/add&draft=${encodeURIComponent(draftId)}&capture=${encodeURIComponent(data.capture)}` : '?/add'} class="grid gap-4" bind:this={tripForm} use:enhance={() => ({ update, result }) => update({ reset: false }).then(() => (result.type === 'failure' && result.data?.newSelfie && data.capture ? checkAgain(String(result.data.error)) : undefined))}>
						{@render details()}
						{#if data.capture}
							<input type="hidden" name="faceToken" value={data.capture} />
							<Alert>{t('trips.identityCaptured')}</Alert>
						{:else}
							<Label>{t('trips.faceToken')}<Input name="faceToken" required placeholder={t('profile.identity.faceTokenPlaceholder')} /></Label>
						{/if}
						<Button type="submit" size="lg" disabled={expiresBefore}>{t('trips.submit')}</Button>
					</form>
				{/if}
			{/if}
		</CardContent>
	</Card>
</div>

<!-- The trip's details, the same before and after the identity check. -->
{#snippet details()}
	<input type="hidden" name="draftId" value={draftId} />
	{#if option?.entryTypes?.length && !option.entryRightReady}
		<!-- ADR-074, ADR-087: chosen with the details, paid only after the identity check. -->
		<fieldset class="grid gap-2 text-sm">
			<legend class="mb-1 font-medium">{t('trips.entry.title', { country: country(option.destination) })}</legend>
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
				{#if !noPhoto}<img src="/files/photos/passport" alt={t('profile.photos.passport')} class="h-24 w-19 shrink-0 rounded-lg bg-muted object-cover" bind:this={photo} />{/if}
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
			<a class="flex min-h-14 items-center gap-3 border-t px-4 font-medium hover:bg-muted" href="/profile"><BookUser class="size-5 shrink-0 text-primary" aria-hidden="true" /><span class="flex-1">{t(expiresBefore ? 'trips.passport.update' : 'trips.passport.changed')}</span><ChevronRight class="size-5 shrink-0 text-muted-foreground rtl:rotate-180" aria-hidden="true" /></a>
		</section>
	{/if}
{/snippet}
