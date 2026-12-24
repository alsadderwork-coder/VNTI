<script lang="ts">
	import { UserPlus, Users } from '@lucide/svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
	const roleName = (code: string) => {
		const stored = data.roles.find((r) => r.code === code);
		const builtIn = t(`staff.role.${code}`);
		return builtIn !== `staff.role.${code}` ? builtIn : ((page.data.locale === 'ar' ? stored?.nameAr : null) ?? stored?.name ?? code);
	};
	type User = (typeof data.users)[number];
	// The account being changed, in a dialog.
	let changing = $state<User | null>(null);
	let switching = $state<User | null>(null);
	let inviting = $state(false);
	const roles = $derived(data.assignable.map((code) => [code, roleName(code)] as const));
</script>

<div class="grid gap-4">
	<PageHeader title={t('nav.staff')} subtitle={t('staff.description')} icon={Users}>
		{#snippet actions()}<Button onclick={() => (inviting = true)}><UserPlus />{t('staff.invite')}</Button>{/snippet}
	</PageHeader>
	{#if form?.error}<Alert variant="destructive" formError>{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<Table columns={[t('staff.account'), t('common.email'), t('staff.role'), t('mov.state'), { label: t('ui.actions'), actions: true }]}>
		{#each data.users as u (u.id)}
			<tr>
				<td>{#if data.canEditAccess}<a class="font-medium text-primary hover:underline" href={`/users/${u.id}`}>{u.displayName}</a>{:else}<span class="font-medium">{u.displayName}</span>{/if}</td>
				<td><span dir="ltr">{u.email}</span><div class="text-xs text-muted-foreground">{t('staff.created', { when: when(u.createdAt) })}</div></td>
				<td>{roleName(u.role)}</td>
				<td>
					<div class="flex flex-wrap gap-1">
						<Badge variant={u.active ? 'success' : 'outline'}>{u.active ? t('staff.active') : t('staff.deactivated')}</Badge>
						{#if u.invitationPending}<Badge variant="warning">{t('staff.pending')}</Badge>{/if}
						{#if u.locked}<Badge variant="destructive">{t('staff.locked')}</Badge>{/if}
					</div>
				</td>
				<td class="actions">
					{#if u.id === data.self}
						<span class="text-xs text-muted-foreground">{t('staff.self')}</span>
					{:else}
						<div class="flex flex-wrap gap-2">
							{#if u.locked}
								<form method="POST" action="?/unlock"><input type="hidden" name="id" value={u.id} /><input type="hidden" name="email" value={u.email} /><Button type="submit" size="sm" variant="outline">{t('staff.unlock')}</Button></form>
							{/if}
							{#if u.invitationPending}
								<form method="POST" action="?/reinvite"><input type="hidden" name="id" value={u.id} /><input type="hidden" name="email" value={u.email} /><Button type="submit" size="sm" variant="outline">{t('staff.newCode')}</Button></form>
							{/if}
							<Button size="sm" variant="outline" onclick={() => (changing = u)}>{t('staff.changeRole')}</Button>
							<Button size="sm" variant="outline" class={u.active ? 'border-destructive/40 text-destructive hover:border-destructive hover:bg-destructive/5' : ''} onclick={() => (switching = u)}>{u.active ? t('staff.deactivate') : t('staff.reactivate')}</Button>
						</div>
					{/if}
				</td>
			</tr>
		{/each}
	</Table>
</div>

<FormDialog bind:open={inviting} title={t('staff.invite')} description={t('staff.invite.description')} action="?/invite" submitLabel={t('staff.send')} cancelLabel={t('ui.cancel')}>
	<Label>{t('common.email')}<Input name="email" type="email" required autocomplete="off" /></Label>
	<Label>{t('case.name')}<Input name="displayName" required maxlength={100} autocomplete="off" /></Label>
	<Label>{t('staff.role')}<Select name="role">{#each roles as [value, text] (value)}<option {value}>{text}</option>{/each}</Select></Label>
</FormDialog>

<FormDialog bind:open={() => changing !== null, (v) => !v && (changing = null)} title={t('staff.changeRole')} description={changing?.email} action="?/role" hidden={{ id: changing?.id, email: changing?.email }} submitLabel={t('staff.changeRole')} cancelLabel={t('ui.cancel')}>
	<Label>{t('staff.role')}<Select name="role" value={changing?.role}>{#each roles as [value, text] (value)}<option {value}>{text}</option>{/each}</Select></Label>
	<Label>{t('common.reasonAudited')}<Textarea name="reason" required rows={3} /></Label>
</FormDialog>

<FormDialog
	bind:open={() => switching !== null, (v) => !v && (switching = null)}
	title={switching?.active ? t('staff.deactivate') : t('staff.reactivate')}
	description={switching?.email}
	action="?/active"
	hidden={{ id: switching?.id, email: switching?.email, active: String(!switching?.active) }}
	submitLabel={switching?.active ? t('staff.deactivate') : t('staff.reactivate')}
	cancelLabel={t('ui.cancel')}
	variant={switching?.active ? 'destructive' : 'default'}>
	<Label>{t('common.reasonAudited')}<Textarea name="reason" required rows={3} /></Label>
</FormDialog>
