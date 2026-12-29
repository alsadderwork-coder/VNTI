<script lang="ts">
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import { FileText, IdCard, Plus } from '@lucide/svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import { invalidateAll } from '$app/navigation';
	import { page } from '$app/state';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Journey from '#lib/ui/Journey.svelte';
	import ApplicantFormView from '@vnti/ui/applicant-form.svelte';
	import { credentialClaims, statusVariant } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import { confirmForMs, isConfirming, openPayment } from '#lib/paid.js';
	import { pick } from '@vnti/ui/content-languages';
	import { untrack } from 'svelte';
	import type { DraftView } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, country, f, status } = $derived(i18n(data.locale));
	// The payment page returned with the checkout that was just paid; stop waiting for its confirmation after a while.
	let gaveUp = $state(false);
	$effect(() => {
		if (!page.url.searchParams.has('paid')) return;
		const timer = setTimeout(() => (gaveUp = true), confirmForMs);
		return () => clearTimeout(timer);
	});
	const confirming = (checkoutUrl: string | null) => !gaveUp && isConfirming(page.url.searchParams.get('paid'), checkoutUrl);
	const confirmingDraft = (id: string) => data.drafts.some((d) => d.id === id && d.status === 'PaymentRequired' && confirming(d.checkoutUrl));
	// Just submitted, and the fee was not ready in time to go straight to the payment page: go there when it is. A fee
	// already due when this page opened (Back from the payment page) stays a button.
	const feeDue = $derived(data.drafts.find((d) => d.status === 'PaymentRequired' && d.checkoutUrl)?.checkoutUrl ?? null);
	const unanswered = $derived(data.drafts.some((d) => ['Draft', 'Submitting', 'Submitted'].includes(d.status)));
	const awaitingFee = untrack(() => data.submitted && !feeDue);
	$effect(() => {
		if (awaitingFee && feeDue) openPayment(feeDue);
	});
	const terminal = new Set(['Granted', 'Suspended', 'Refused', 'Withdrawn', 'Revoked', 'NotAccepted']);
	const closedRenewal = new Set(['NotAccepted', 'Withdrawn', 'Refused']);
	const renewing = $derived(new Set(data.drafts.filter((d) => d.renewsDraftId && !closedRenewal.has(d.status)).map((d) => d.renewsDraftId)));
	/** ADR-074: colour of the application's sub status. */
	const subVariant = (sub: string) =>
		({ Approved: 'success', PartiallyApproved: 'warning', Refused: 'destructive', Expired: 'secondary', Withdrawn: 'secondary', ActionNeeded: 'warning', Draft: 'warning', AwaitingPayment: 'warning' })[sub] ?? 'secondary';
	// Renewal is offered from the day the expiry reminder goes out (90 days before), or after expiry.
	const renewFromMs = 90 * 24 * 60 * 60 * 1000;
	const dueForRenewal = (a: DraftView) => a.role !== 'HomeApproval' && !renewing.has(a.id) && (a.status === 'Expired' || (a.status === 'Granted' && !!a.validUntil && Date.parse(a.validUntil) - Date.now() <= renewFromMs));
	const anyGranted = $derived(data.drafts.some((d) => d.status === 'Granted'));
	const pending = $derived(data.drafts.some((d) => ['Submitting', 'Submitted', 'InAssessment', 'UnderReconsideration', 'WaitingForApproval'].includes(d.status) || confirmingDraft(d.id)));

	const stopState = (s: string): 'done' | 'refused' | 'active' | 'waiting' =>
		s === 'Granted' ? 'done' : ['Refused', 'Revoked', 'NotAccepted', 'Withdrawn', 'NotForwarded'].includes(s) ? 'refused' : ['WaitingForApproval', 'Submitting', 'Suspended'].includes(s) ? 'waiting' : 'active';

	let walletReset = $state(false);
	/** ADR-083: the unpaid application to discard, once confirmed. */
	let discarding = $state(false);
	const unpaid = $derived(data.submissions.find((s) => s.subStatus === 'Draft'));
	const isDraft = (d: DraftView) => !!unpaid?.applications.some((a) => a.id === d.id);

	// Applications move on the destination's side; refresh while any is in progress.
	$effect(() => {
		if (!pending) return;
		const timer = setInterval(() => invalidateAll(), 5000);
		return () => clearInterval(timer);
	});
</script>

<div class="grid gap-4">
	<PageHeader title={t('applications.title')} subtitle={t('applications.lead')} icon={FileText}>
		{#snippet actions()}{#if !data.open || data.canAdd}<Button href="/apply"><Plus />{data.open ? t('applications.addCountries') : t('applications.new')}</Button>{/if}{/snippet}
	</PageHeader>

	<!-- Nothing is "submitted" while its first fee is due: then the draft and its Pay button say what to do. -->
	{#if data.submitted && !feeDue}<Alert>{t(unanswered ? 'applications.preparing' : 'applications.submitted')}</Alert>{/if}
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form && 'discarded' in form}<Alert>{t('applications.draft.discarded')}</Alert>{/if}
	{#if form && 'walletReset' in form}<Alert>{t('applications.walletReset.done')}</Alert>{/if}

	{#if anyGranted}
		<div class="flex flex-wrap items-center justify-between gap-3 rounded-xl border bg-card p-4 text-sm">
			<Button href="/card" variant="outline" size="sm"><IdCard />{t('applications.card')}</Button>
			<Button type="button" variant="ghost" size="sm" onclick={() => (walletReset = true)}>{t('applications.walletReset.title')}</Button>
		</div>
	{/if}

	<FormDialog bind:open={walletReset} title={t('applications.walletReset.title')} description={t('applications.walletReset.body')} action="?/walletReset" submitLabel={t('applications.walletReset.button')} cancelLabel={t('ui.cancel')} variant="destructive" />

	<FormDialog bind:open={discarding} title={t('applications.draft.discard')} description={t('applications.draft.discardBody')} action="?/draftDiscard" hidden={{ id: unpaid?.id }} submitLabel={t('applications.draft.discard')} cancelLabel={t('ui.cancel')} variant="destructive" />

	{#if data.submissions.length}
		<div class="grid gap-3">
			<h2 class="text-lg font-semibold tracking-tight">{t('applications.submissions')}</h2>
			<p class="text-xs text-muted-foreground">{t('applications.oneRule')}</p>
			{#each data.submissions as sub (sub.id)}
				<div class="grid gap-4 rounded-[1.5rem] border bg-card p-4 text-sm shadow-soft sm:p-5">
					<div class="flex flex-wrap items-center gap-2">
						{#if sub.main && sub.subStatus}
							<Badge variant={sub.main === 'Completed' ? 'outline' : 'secondary'}>{t(`status.main.${sub.main}`)}</Badge>
							<Badge variant={subVariant(sub.subStatus) as never}>{sub.applications.some((a) => confirmingDraft(a.id)) ? t('pay.confirming') : t(`status.sub.${sub.subStatus}`)}</Badge>
						{:else}
							<Badge variant={statusVariant(sub.status) as never}>{status(sub.status)}</Badge>
						{/if}
						<span class="font-medium">{t(sub.firstApproval === 'Home' ? 'applications.sub.home' : 'applications.sub.primary', { country: country(sub.firstApprover) })}</span>
						{#if sub.paymentMode === 'single'}<span class="text-muted-foreground">· {t('applications.sub.single', { country: country(sub.firstApprover) })}</span>{/if}
						<span class="ms-auto text-xs text-muted-foreground">{f.dateTime(sub.createdAt)}</span>
					</div>
					<Journey stops={[...sub.applications].sort((a, b) => (a.role === 'HomeApproval' ? -1 : b.role === 'HomeApproval' ? 1 : 0)).map((a) => ({ key: a.id, title: a.role === 'HomeApproval' ? t('applications.homeApproval') : country(a.destination), detail: confirmingDraft(a.id) ? t('pay.confirming') : status(a.status), state: stopState(a.status) }))} />
					<p class="text-xs text-muted-foreground">{sub.cardReleasedAt ? t('applications.sub.card') : t('applications.sub.cardWaiting')}</p>
					{#if sub.approvedUntil}<p class="text-xs">{t('applications.sub.approvedUntil', { country: country(sub.firstApprover), when: f.date(sub.approvedUntil) })}</p>{/if}
					{#if sub.subStatus === 'Draft' && !sub.applications.some((a) => confirmingDraft(a.id))}
						<Alert title={t('applications.draft.title')}>{t('applications.draft.body')}</Alert>
						<div class="flex flex-wrap gap-2">
							<form method="POST" action="?/draftEdit"><input type="hidden" name="id" value={sub.id} /><Button type="submit" variant="outline" size="sm">{t('applications.draft.edit')}</Button></form>
							<Button type="button" variant="ghost" size="sm" class="text-destructive hover:text-destructive" onclick={() => (discarding = true)}>{t('applications.draft.discard')}</Button>
						</div>
					{/if}
					{#if sub.open}
						{@const renewable = sub.applications.filter(dueForRenewal)}
						{#if renewable.length}
							<details class="min-w-0 rounded-lg border p-3">
								<summary class="cursor-pointer text-sm font-medium">{t('applications.renew.button')}</summary>
								<form method="POST" action="?/renewApplication" class="mt-3 grid gap-3">
									<input type="hidden" name="id" value={sub.id} />
									<p class="text-xs text-muted-foreground">{t('applications.renew.lead')}</p>
									<div class="grid gap-1.5">
										{#each renewable as a (a.id)}
											<label class="flex items-start gap-2 text-sm"><input type="checkbox" name="application" value={a.id} checked class="mt-0.5 size-4" /><span>{country(a.destination)} <span class="text-xs text-muted-foreground">{a.status === 'Expired' ? status(a.status) : t('applications.renew.until', { when: a.validUntil ? f.date(a.validUntil) : '' })}</span></span></label>
										{/each}
									</div>
									<label class="flex items-start gap-2 text-sm"><input type="checkbox" name="consent" required class="mt-0.5 size-4" /><span>{t('apply.consent')}</span></label>
									<div><Button type="submit" variant="outline" size="sm">{t('applications.renew.button')}</Button></div>
								</form>
							</details>
						{/if}
					{/if}
				</div>
			{/each}
		</div>
	{/if}

	{#each data.drafts as d (d.id)}
		{@const claims = credentialClaims(d.credentialJws)}
		{@const authz = (claims?.vnti_authz ?? null) as Record<string, unknown> | null}
		<Card>
			<CardHeader>
						<CardTitle class="text-lg">{d.role === 'HomeApproval' ? `${t('applications.homeApproval')} (${country(d.destination)})` : country(d.destination)} <span class="ms-1 font-mono text-xs font-normal text-muted-foreground">{d.productCode} v{d.productVersion}</span></CardTitle>
						<CardDescription>
							<span dir="ltr">{d.applicationNumber ?? t('applications.numberPending')}</span>{d.expedited ? ` · ${t('applications.expedited')}` : ''}{d.priority ? ` · ${t('applications.priority')}` : ''}{d.renewsDraftId ? ` · ${t('applications.renewal')}` : ''} · {t('applications.updated', { when: f.dateTime(d.updatedAt) })}
						</CardDescription>
				{#snippet actions()}<Badge variant={statusVariant(d.status) as never}>{confirmingDraft(d.id) ? t('pay.confirming') : status(d.status)}</Badge>{/snippet}
			</CardHeader>
			<CardContent class="grid gap-4">
				{#if d.nextAction && !confirmingDraft(d.id)}<p class="text-sm">{d.nextAction}</p>{/if}
				{#if d.decisionReasonLabel || d.decisionNote}
					<div class="rounded-lg border bg-muted/40 p-3 text-sm">
						{#if d.decisionReasonLabel}<p><span class="font-medium">{t('applications.decisionReason')}</span> {pick(d.decisionReasonLabel, data.locale) ?? d.decisionReason}</p>{/if}
						{#if d.decisionNote}<p class="mt-1 whitespace-pre-line">{t('applications.decisionNote', { note: d.decisionNote })}</p>{/if}
					</div>
				{/if}

				{#if d.quote}
					<div class="rounded-lg border p-3 text-sm">
						{#each d.quote.lines as line (line.code)}
							<div class="flex justify-between gap-3"><span class="min-w-0">{line.label}{#if line.exempted} ({t('quote.exempt')}){/if}</span><span>{f.money(line.amount, d.quote.currency)}</span></div>
						{/each}
						<div class="mt-1 flex justify-between border-t pt-1 font-medium"><span>{t('applications.total')}</span><span>{f.money(d.quote.total, d.quote.currency)}</span></div>
					</div>
				{/if}

				{#if data.sent.some((x) => x.draftId === d.id)}
					<div class="rounded-lg border p-3 text-sm">
						<div class="mb-1 font-medium">{t('applications.documents')}</div>
						{#each data.sent.filter((x) => x.draftId === d.id) as doc (doc.id)}
							<div class="flex flex-wrap justify-between gap-x-3 text-xs"><span dir="auto" class="min-w-0 break-all">{doc.fileName}</span><span class="text-muted-foreground">{doc.sentAt ? f.dateTime(doc.sentAt) : ''}</span></div>
						{/each}
					</div>
				{/if}

				{#if d.identityCheckUrl}
					<div class="grid gap-2 rounded-lg border border-primary/40 bg-primary/5 p-3 text-sm">
						<span>{t('applications.identityCheck', { destination: d.destination })}</span>
						<!-- Ahmad 22 December 2026: the provider's page sends the traveller back here when the check is done. -->
						<div><Button href={`${d.identityCheckUrl}${d.identityCheckUrl.includes('?') ? '&' : '?'}return=${encodeURIComponent(`${page.url.origin}/applications`)}`}>{t('applications.identityCheck.open')}</Button></div>
					</div>
				{/if}

				{#if confirmingDraft(d.id)}
					<p role="status">{t('pay.confirmingLong')}</p>
				{:else if d.status === 'PaymentRequired' && d.checkoutUrl}
					<div><Button href={d.checkoutUrl}>{t('applications.pay', { amount: d.quote ? f.money(d.quote.total, d.quote.currency) : '' })}</Button></div>
					<p class="text-xs text-muted-foreground">{t('apply.noRefund')}</p>
				{/if}

				{#if d.status === 'InformationRequested' && d.informationRequest}
					{@const ir = d.informationRequest}
					<form method="POST" action="?/respond" enctype="multipart/form-data" class="grid gap-3 rounded-lg border p-3">
						<input type="hidden" name="id" value={d.id} />
						<input type="hidden" name="requestId" value={ir.id} />
						<div class="text-sm"><span class="font-medium">{t('applications.asks')}</span> {ir.question}</div>
						<div class="text-xs text-muted-foreground">{t('applications.respondBy', { when: f.dateTime(ir.respondBy) })}</div>
						{#each ir.documents ?? [] as doc, i (i)}
							<Label>
								<span>{doc.name}</span>
								<input type="file" name={`rfi-${i + 1}`} accept="application/pdf,image/jpeg,image/png" required={doc.required} class="text-sm file:me-3 file:rounded-md file:border file:bg-muted file:px-3 file:py-1.5" />
							</Label>
						{/each}
						{#if ir.documents?.length}<span class="text-xs text-muted-foreground">{t('applications.replyFiles')}</span>{/if}
						{#if ir.form}
							<ApplicantFormView layout={ir.form.layout} language={page.data.locale} defaultLanguage={ir.form.defaultLanguage} lookups={ir.form.lookups} namePrefix="form:" chooseLabel={t('apply.choose')} />
						{/if}
						<Label>{t('applications.answer')}<Textarea name="response" required={!ir.documents?.length && !ir.form} maxlength={4000} /></Label>
						<div><Button type="submit">{t('applications.sendAnswer')}</Button></div>
					</form>
				{/if}

				{#if d.status === 'Refused' && data.reconsideration[`${d.destination}:${d.productCode}`]}
					<details class="rounded-lg border p-3">
						<summary class="cursor-pointer text-sm font-medium">{t('applications.reconsider', { destination: country(d.destination), days: data.reconsideration[`${d.destination}:${d.productCode}`] ?? 0 })}</summary>
						<form method="POST" action="?/reconsider" class="mt-3 grid gap-3">
							<input type="hidden" name="id" value={d.id} />
							<Label>{t('applications.grounds')}<Textarea name="grounds" required maxlength={4000} /></Label>
							<div><Button type="submit" variant="outline">{t('applications.requestReconsideration')}</Button></div>
						</form>
					</details>
				{/if}

				{#if d.status === 'RequiresRelink'}
					<Alert title={t('applications.relink.title')}>{t('applications.relink.body')}</Alert>
					<form method="POST" action="?/relink"><input type="hidden" name="id" value={d.id} /><Button type="submit">{t('applications.relink.button')}</Button></form>
				{/if}

				{#if claims}
					<div class="rounded-lg border border-success/40 bg-success/5 p-3 text-sm">
						<div class="mb-1 font-medium">{t('applications.authorisation', { number: String(authz?.number ?? '') })}</div>
						<div>{t('applications.validUntil', { when: d.validUntil ? f.date(d.validUntil) : 'n/a' })}</div>
						<details class="mt-2">
							<summary class="cursor-pointer text-xs text-muted-foreground">{t('applications.credential')}</summary>
							<pre class="mt-2 overflow-x-auto text-xs" dir="ltr">{JSON.stringify(claims, null, 2)}</pre>
							<textarea readonly dir="ltr" aria-label={t('applications.credential')} class="mt-2 h-20 w-full rounded-lg border bg-card p-2 font-mono text-xs">{d.credentialJws}</textarea>
						</details>
						{#if d.walletOffer}
							<div class="mt-3 grid gap-2 border-t pt-3">
								<div class="font-medium">{t('applications.wallet.title')}</div>
								<p class="text-xs text-muted-foreground">{t('applications.wallet.body')}</p>
								<div><a class={buttonClass('outline', 'sm')} href={d.walletOffer}>{t('applications.wallet.open')}</a></div>
								<form method="POST" action="?/walletCode" class="flex flex-wrap items-center gap-2">
									<input type="hidden" name="id" value={d.id} />
									<Button type="submit" variant="ghost" size="sm">{t('applications.wallet.emailCode')}</Button>
									{#if form && 'walletCodeSent' in form && form.walletCodeSent === d.id}<span class="text-xs text-muted-foreground">{t('applications.wallet.codeSent')}</span>{/if}
								</form>
								<details>
									<summary class="cursor-pointer text-xs text-muted-foreground">{t('applications.wallet.copy')}</summary>
									<textarea readonly dir="ltr" aria-label={t('applications.wallet.copy')} class="mt-2 h-16 w-full rounded-lg border bg-card p-2 font-mono text-xs">{d.walletOffer}</textarea>
								</details>
							</div>
						{/if}
					</div>
				{/if}

				{#if !isDraft(d) && !terminal.has(d.status) && d.status !== 'Submitting'}
					<form method="POST" action="?/withdraw"><input type="hidden" name="id" value={d.id} /><Button type="submit" variant="ghost" size="sm">{t('applications.withdraw')}</Button></form>
				{/if}
			</CardContent>
		</Card>
	{:else}
		<EmptyState icon={FileText} title={t('applications.none')}><Button href="/apply">{t('applications.noneLink')}</Button></EmptyState>
	{/each}
</div>
