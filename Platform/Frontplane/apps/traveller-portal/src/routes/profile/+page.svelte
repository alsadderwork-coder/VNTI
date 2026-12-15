<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Select from '@vnti/ui/select.svelte';
	import { statusVariant } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const profile = $derived(data.profile);
	const { t, f, status } = $derived(i18n(data.locale));
	const activeDocument = $derived(profile.documents.find((d) => d.status === 'Active' && d.documentType === 'P'));
	const typeLabel = (code: string) => data.documentTypes.find((t) => t.code === code)?.label ?? code;
	const scripts = ['Arab', 'Latn', 'Cyrl', 'Grek', 'Hebr', 'Deva', 'Thai', 'Hani'];
</script>

<div class="grid gap-6">
	<div class="flex items-center justify-between">
		<div>
			<h1 class="text-2xl font-semibold">{t('profile.title')}</h1>
			<p class="text-sm text-muted-foreground">{t('profile.lead')}</p>
		</div>
		<Badge variant={statusVariant(profile.status) as never}>{status(profile.status)}</Badge>
	</div>

	{#if profile.status === 'DuplicateReview' || profile.status === 'ContinuityReview'}
		<Alert title={t('profile.underReview.title')}>{t('profile.underReview.body')}</Alert>
	{/if}

	<Card>
		<CardHeader>
			<CardTitle>{t('profile.personal.title')}</CardTitle>
			<CardDescription>{t('profile.personal.lead')}</CardDescription>
		</CardHeader>
		<CardContent>
			<form method="POST" action="?/personal" class="grid gap-4 sm:grid-cols-2">
				{#if form?.section === 'personal' && form.error}<Alert variant="destructive" class="sm:col-span-2">{form.error}</Alert>{/if}
				{#if form?.section === 'personal' && form.saved}<Alert class="sm:col-span-2">{t('profile.saved')}</Alert>{/if}
				<Label>{t('field.givenNames')}<Input name="givenNames" required value={profile.personal?.givenNames ?? ''} /></Label>
				<Label>{t('field.surname')}<Input name="surname" required value={profile.personal?.surname ?? ''} /></Label>
				<Label>{t('field.dateOfBirth')}<Input name="dateOfBirth" type="date" required value={profile.personal?.dateOfBirth ?? ''} /></Label>
				<Label>{t('field.nationality')}<Input name="nationality" required maxlength={3} minlength={3} value={profile.personal?.nationality ?? ''} /></Label>
				<fieldset class="grid gap-2 text-sm sm:col-span-2">
					<legend class="mb-1 text-muted-foreground">{t('profile.personal.nonMember')}</legend>
					<label class="flex items-start gap-2"><input type="radio" name="memberVisit" value="" checked class="mt-0.5 size-4" /><span>{t('profile.personal.member')}</span></label>
					<label class="flex items-start gap-2"><input type="radio" name="memberVisit" value="latest" class="mt-0.5 size-4" /><span>{t('profile.personal.latestVisit', { country: data.homeCountry || '?' })}</span></label>
					<label class="flex items-start gap-2"><input type="radio" name="memberVisit" value="first" class="mt-0.5 size-4" /><span>{t('profile.personal.firstVisit', { country: data.homeCountry || '?' })}</span></label>
				</fieldset>
				<div class="sm:col-span-2"><Button type="submit">{t('profile.personal.save')}</Button></div>
			</form>
		</CardContent>
	</Card>

	<Card>
		<CardHeader>
			<CardTitle>{t('profile.documents.title')}</CardTitle>
			<CardDescription>{t('profile.documents.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			{#if profile.documents.length}
				<table class="w-full text-sm">
					<thead class="text-start text-muted-foreground">
						<tr><th class="py-1">{t('profile.documents.type')}</th><th>{t('profile.documents.number')}</th><th>{t('profile.documents.issuer')}</th><th>{t('profile.documents.expires')}</th><th>{t('profile.documents.chip')}</th><th>{t('profile.documents.status')}</th></tr>
					</thead>
					<tbody>
						{#each profile.documents as doc (doc.id)}
							<tr class="border-t">
								<td class="py-2">{typeLabel(doc.documentType)}</td>
								<td class="font-mono" dir="ltr">{doc.numberMasked}</td>
								<td>{doc.issuingCountry}</td>
								<td>{f.date(doc.expiresOn)}</td>
								<td>{status(doc.chipStatus)}</td>
								<td><Badge variant={statusVariant(doc.status) as never}>{status(doc.status)}</Badge></td>
							</tr>
						{/each}
					</tbody>
				</table>
			{/if}
			<form method="POST" action="?/document" class="grid gap-4 sm:grid-cols-4">
				{#if form?.section === 'document' && form.error}<Alert variant="destructive" class="sm:col-span-4">{form.error}</Alert>{/if}
				<Label>{t('profile.documents.documentType')}<Select name="documentType">{#each data.documentTypes as t (t.code)}<option value={t.code}>{t.label}</option>{/each}</Select></Label>
				<Label>{t('profile.documents.issuingState')}<Input name="issuingCountry" required maxlength={3} minlength={3} /></Label>
				<Label>{t('profile.documents.documentNumber')}<Input name="number" required /></Label>
				<Label>{t('profile.documents.expiryDate')}<Input name="expiresOn" type="date" required /></Label>
				<div class="sm:col-span-4">
					<Button type="submit" variant={activeDocument ? 'outline' : 'default'}>{t('profile.documents.add')}</Button>
				</div>
			</form>
			<p class="text-xs text-muted-foreground">{t('profile.documents.testNumbers')}</p>
		</CardContent>
	</Card>

	<Card>
		<CardHeader>
			<CardTitle>{t('profile.names.title')}</CardTitle>
			<CardDescription>{t('profile.names.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			{#if form?.section === 'names' && form.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			{#if profile.names.length}
				<table class="w-full text-sm">
					<thead class="text-start text-muted-foreground"><tr><th class="py-1">{t('profile.names.name')}</th><th>{t('profile.names.script')}</th><th>{t('profile.names.kind')}</th><th>{t('profile.names.scheme')}</th><th></th></tr></thead>
					<tbody>
						{#each profile.names as n (n.id)}
							<tr class="border-t">
								<td class="py-2" dir="auto">{n.givenNames} {n.surname}</td>
								<td>{t(`script.${n.script}`)}</td>
								<td>{t(`purpose.${n.purpose}`)}</td>
								<td>{n.transliterationScheme ?? ''}</td>
								<td><form method="POST" action="?/nameRemove"><input type="hidden" name="id" value={n.id} /><Button type="submit" size="sm" variant="ghost">{t('profile.names.remove')}</Button></form></td>
							</tr>
						{/each}
					</tbody>
				</table>
			{/if}
			<form method="POST" action="?/nameAdd" class="grid gap-4 sm:grid-cols-3">
				<Label>{t('profile.names.script')}<Select name="script">{#each scripts as code (code)}<option value={code}>{t(`script.${code}`)}</option>{/each}</Select></Label>
				<Label>{t('profile.names.kind')}<Select name="purpose"><option value="native">{t('profile.names.native')}</option><option value="alias">{t('profile.names.alias')}</option><option value="previous">{t('profile.names.previous')}</option></Select></Label>
				<Label>{t('profile.names.schemeOptional')}<Input name="transliterationScheme" maxlength={60} placeholder={t('profile.names.schemePlaceholder')} /></Label>
				<Label>{t('field.givenNames')}<Input name="givenNames" required dir="auto" /></Label>
				<Label>{t('field.surname')}<Input name="surname" required dir="auto" /></Label>
				<div class="flex items-end"><Button type="submit" variant="outline">{t('profile.names.add')}</Button></div>
			</form>
		</CardContent>
	</Card>

	<Card>
		<CardHeader>
			<CardTitle>{t('profile.identity.title')}</CardTitle>
			<CardDescription>{t('profile.identity.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			<form method="POST" action="?/identity" class="flex flex-wrap items-end gap-3">
				{#if form?.section === 'identity' && form.error}<Alert variant="destructive" class="w-full">{form.error}</Alert>{/if}
				<Label class="min-w-64 flex-1">{t('profile.identity.faceToken')}<Input name="faceToken" required placeholder={t('profile.identity.faceTokenPlaceholder')} /></Label>
				<Button type="submit" disabled={!activeDocument}>{t('profile.identity.verify')}</Button>
			</form>
			<p class="text-xs text-muted-foreground">{t('profile.identity.testTokens')}</p>
			{#if profile.evidence.length}
				<table class="w-full text-sm">
					<thead class="text-start text-muted-foreground">
						<tr><th class="py-1">{t('profile.evidence.kind')}</th><th>{t('profile.evidence.outcome')}</th><th>{t('profile.evidence.confidence')}</th><th>{t('profile.evidence.provider')}</th><th>{t('profile.evidence.when')}</th></tr>
					</thead>
					<tbody>
						{#each profile.evidence as e (e.id)}
							<tr class="border-t">
								<td class="py-2">{status(e.kind)}</td>
								<td><Badge variant={e.outcome === 'Passed' ? 'success' : e.outcome === 'Failed' ? 'destructive' : 'warning'}>{status(e.outcome)}</Badge></td>
								<td>{e.confidence ?? 'n/a'}</td>
								<td>{e.provider}</td>
								<td>{f.dateTime(e.observedAt)}</td>
							</tr>
						{/each}
					</tbody>
				</table>
			{/if}
		</CardContent>
	</Card>

	<Card>
		<CardHeader>
			<CardTitle>{t('profile.financial.title')}</CardTitle>
			<CardDescription>{t('profile.financial.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			{#if form?.section === 'financial' && form.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			<form method="POST" action="?/openBanking" class="flex flex-wrap items-end gap-3">
				<Label class="min-w-64 flex-1">{t('profile.financial.connect')}
					<Select name="bankId">
						<option value="synthetic-bank-a">Synthetic Bank A</option>
						<option value="synthetic-bank-b">Synthetic Bank B</option>
					</Select>
				</Label>
				<Button type="submit" variant="outline">{t('profile.financial.connectButton')}</Button>
			</form>
			<form method="POST" action="?/financialUpload" enctype="multipart/form-data" class="flex flex-wrap items-end gap-3">
				<Label class="min-w-64 flex-1">{t('profile.financial.upload')}
					<Input type="file" name="file" accept="application/pdf,image/jpeg,image/png" required />
				</Label>
				<Button type="submit">{t('profile.financial.uploadButton')}</Button>
			</form>
			{#if data.financial.length}
				<table class="w-full text-sm">
					<thead class="text-start text-muted-foreground">
						<tr><th class="py-1">{t('profile.financial.source')}</th><th>{t('profile.financial.type')}</th><th>{t('profile.financial.average')}</th><th>{t('profile.financial.checks')}</th><th></th></tr>
					</thead>
					<tbody>
						{#each data.financial as fin (fin.id)}
							<tr class="border-t align-top">
								<td class="py-2">{fin.method === 'open-banking' ? t('profile.financial.bankConnection') : fin.fileName}</td>
								<td>{status(fin.documentClass ?? 'Unknown')}</td>
								<td>{fin.assertions?.averageBalance ?? 'n/a'} {fin.assertions?.currency ?? ''}</td>
								<td>
									{#if fin.issues.length === 0}<Badge variant="success">{t('profile.financial.noIssues')}</Badge>{:else}
										{#each fin.issues as i (i.code + i.detail)}<div class="text-xs">{i.detail}</div>{/each}
									{/if}
								</td>
								<td>
									<form method="POST" action="?/financialDelete"><input type="hidden" name="id" value={fin.id} /><Button type="submit" variant="ghost" size="sm">{t('profile.financial.delete')}</Button></form>
								</td>
							</tr>
						{/each}
					</tbody>
				</table>
			{/if}
		</CardContent>
	</Card>
	<Card>
		<CardHeader>
			<CardTitle>{t('profile.employer.title')}</CardTitle>
			<CardDescription>{t('profile.employer.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-4">
			{#if form?.section === 'employer' && form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
			{#if form?.section === 'employer' && 'informed' in form && form.informed?.length}<Alert>{t('profile.employer.informed', { destinations: form.informed.join(', ') })}</Alert>{/if}
			<form method="POST" action="?/employer" class="grid gap-4 sm:grid-cols-2">
				<Label>{t('profile.employer.organisation')}<Input name="organisation" required maxlength={200} value={data.employer?.organisation ?? ''} /></Label>
				<Label>{t('profile.employer.role')}<Input name="role" required maxlength={100} value={data.employer?.role ?? ''} /></Label>
				<Label>{t('profile.employer.country')}<Input name="country" required minlength={3} maxlength={3} dir="ltr" value={data.employer?.country ?? ''} /></Label>
				<Label>{t('profile.employer.registration')}<Input name="registrationNumber" maxlength={100} dir="ltr" value={data.employer?.registrationNumber ?? ''} /></Label>
				<div class="flex gap-2 sm:col-span-2">
					<Button type="submit">{t('profile.employer.save')}</Button>
				</div>
			</form>
			{#if data.employer}
				<form method="POST" action="?/employer"><input type="hidden" name="remove" value="1" /><Button type="submit" variant="ghost" size="sm">{t('profile.employer.remove')}</Button></form>
			{/if}
		</CardContent>
	</Card>

	{#if data.attestations}
		{@const att = data.attestations}
		{@const latest = att.requests[0]}
		<Card>
			<CardHeader>
				<CardTitle>{t('profile.attestation.title')}</CardTitle>
				<CardDescription>{t('profile.attestation.lead')}</CardDescription>
			</CardHeader>
			<CardContent class="grid gap-4 text-sm">
				{#if form?.section === 'attestation' && form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
				{#each att.requests as r (r.id)}
					<div class="flex flex-wrap items-center justify-between gap-2 rounded-md border p-3">
						<span>{r.homeCountry} · {f.dateTime(r.requestedAt)}{r.forCurrentPassport ? '' : ` · ${t('profile.attestation.oldPassport')}`}</span>
						<span class="flex items-center gap-2">
							{#if r.expiresAt && r.status === 'Issued'}<span class="text-xs text-muted-foreground">{t('card.until', { when: f.date(r.expiresAt) })}</span>{/if}
							<Badge variant={statusVariant(r.status) as never}>{status(r.status)}</Badge>
						</span>
						{#if r.reason}<p class="w-full text-xs text-muted-foreground">{r.reason}</p>{/if}
					</div>
				{/each}
				{#if !att.offer.available}
					<p class="text-muted-foreground">{t('profile.attestation.notOffered', { nationality: att.offer.nationality || '?' })}</p>
				{:else if !latest || !latest.forCurrentPassport || latest.status === 'Refused' || latest.status === 'Revoked' || (latest.expiresAt && new Date(latest.expiresAt) < new Date())}
					<form method="POST" action="?/homeAttestation" class="grid gap-3">
						<p class="text-muted-foreground">{t('profile.attestation.offer', { country: att.offer.homeCountry ?? '' })}</p>
						<label class="flex items-start gap-2"><input type="checkbox" name="consent" required class="mt-0.5 size-4" /><span>{t('profile.attestation.consent', { country: att.offer.homeCountry ?? '' })}</span></label>
						<div><Button type="submit" variant="outline" disabled={!activeDocument}>{t('profile.attestation.request')}</Button></div>
					</form>
				{/if}
			</CardContent>
		</Card>
	{/if}
</div>
