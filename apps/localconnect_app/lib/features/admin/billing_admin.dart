import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../../core/network/api_client.dart';
import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import '../../core/widgets/form.dart';
import 'proof_viewer.dart';
import 'providers.dart';
import 'widgets.dart';

int? _wholeNumber(String text, String label) {
  if (text.trim().isEmpty) return null;
  return int.tryParse(text.trim()) ?? (throw ApiException('Enter $label as a whole number.'));
}

class BillingSection extends ConsumerStatefulWidget {
  const BillingSection({super.key});

  @override
  ConsumerState<BillingSection> createState() => _BillingSectionState();
}

class _BillingSectionState extends ConsumerState<BillingSection> {
  PaymentFilter _filter = (status: 'PendingReview', page: 1);

  Future<void> _editSettings(BillingSettings s) => showFormDialog(
    context,
    title: 'EFT banking details',
    submitLabel: 'Save details',
    success: 'Banking details saved',
    fields: [
      FieldSpec('accountName', 'Account name', initial: s.accountName ?? ''),
      FieldSpec('bankName', 'Bank', initial: s.bankName ?? ''),
      FieldSpec('accountNumber', 'Account number', initial: s.accountNumber ?? '', keyboard: TextInputType.number),
      FieldSpec('branchCode', 'Branch code', initial: s.branchCode ?? '', keyboard: TextInputType.number),
      FieldSpec('instructions', 'Instructions for payers (optional)', initial: s.instructions ?? '', lines: 2),
      FieldSpec(
        'freeItemLimit',
        'Free listed items (blank for unlimited)',
        initial: '${s.freeItemLimit ?? ''}',
        keyboard: TextInputType.number,
      ),
    ],
    onSubmit: (v) async {
      await ref.read(apiClientProvider).put('/admin/billing/settings', {
        ...v,
        'freeItemLimit': _wholeNumber(v['freeItemLimit']!, 'the free item limit'),
      });
      reloadAdmin(ref);
    },
  );

  Future<void> _editPlan(Plan? plan) => showFormDialog(
    context,
    title: plan == null ? 'Add plan' : 'Edit ${plan.name}',
    submitLabel: 'Save plan',
    success: 'Plan saved',
    fields: [
      FieldSpec('name', 'Plan name', initial: plan?.name ?? '', required: true),
      FieldSpec('description', 'Description', initial: plan?.description ?? '', lines: 2),
      FieldSpec(
        'priceZar',
        'Price in rand',
        initial: plan?.priceZar.toStringAsFixed(2) ?? '',
        required: true,
        keyboard: TextInputType.number,
      ),
      FieldSpec('periodDays', 'Lasts how many days', initial: '${plan?.periodDays ?? ''}', required: true, keyboard: TextInputType.number),
      FieldSpec(
        'maxCatalogueItems',
        'Listed items allowed (blank for unlimited)',
        initial: '${plan?.maxCatalogueItems ?? ''}',
        keyboard: TextInputType.number,
      ),
      FieldSpec(
        'featured',
        'Featured in search',
        initial: '${plan?.featured ?? false}',
        required: true,
        choices: const {'false': 'No', 'true': 'Yes'},
      ),
      FieldSpec(
        'isActive',
        'Availability',
        initial: '${plan?.isActive ?? true}',
        required: true,
        choices: const {'true': 'On sale', 'false': 'Withdrawn'},
      ),
    ],
    onSubmit: (v) async {
      final body = {
        ...v,
        'priceZar':
            double.tryParse(v['priceZar']!.trim().replaceAll(',', '.')) ?? (throw const ApiException('Enter the price as a number.')),
        'periodDays': _wholeNumber(v['periodDays']!, 'the number of days'),
        'maxCatalogueItems': _wholeNumber(v['maxCatalogueItems']!, 'the item limit'),
        'featured': v['featured'] == 'true',
        'isActive': v['isActive'] == 'true',
      };
      final api = ref.read(apiClientProvider);
      await (plan == null ? api.post('/admin/billing/plans', body) : api.put('/admin/billing/plans/${plan.id}', body));
      reloadAdmin(ref);
    },
  );

  Widget _review(Payment p, {required bool approve}) {
    final label = approve ? 'Approve' : 'Reject';
    return OutlinedButton(
      onPressed: () => showFormDialog(
        context,
        title: approve
            ? 'Approve ${p.reference}? Only do this once ${money(p.amountZar)} shows in the bank account.'
            : 'Reject ${p.reference}',
        submitLabel: approve ? 'Confirm payment received' : 'Confirm rejection',
        success: approve ? 'Payment approved' : 'Payment rejected',
        fields: [FieldSpec('note', approve ? 'Note (optional)' : 'Reason shown to the business', required: !approve, lines: 2)],
        onSubmit: (v) async {
          await ref.read(apiClientProvider).post('/admin/billing/payments/${p.id}/${label.toLowerCase()}', v);
          reloadAdmin(ref);
        },
      ),
      child: Text(label),
    );
  }

  @override
  Widget build(BuildContext context) {
    final heading = Theme.of(context).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w700);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text('Payments', style: heading),
        Choices<String?>(
          const [('PendingReview', 'To review'), ('Approved', 'Approved'), ('Rejected', 'Rejected'), (null, 'All')],
          selected: _filter.status,
          onSelected: (status) => setState(() => _filter = (status: status, page: 1)),
        ),
        AsyncView(
          value: ref.watch(adminPaymentsProvider(_filter)),
          onRetry: () => reloadAdmin(ref),
          data: (page) => Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (page.items.isEmpty) const EmptyState(icon: Icons.payments_outlined, title: 'No payments in this list'),
              for (final p in page.items)
                Record(
                  '${p.reference} · ${money(p.amountZar)}',
                  ['${p.businessName} · ${p.planName} · ${date(p.createdAt)}', ?p.reviewNote].join('\n'),
                  status: p.status,
                  actions: [
                    if (p.proofFileName != null)
                      TextButton.icon(
                        onPressed: () => showProof(context, ref, p),
                        icon: const Icon(Icons.receipt_long_outlined, size: 18),
                        label: const Text('View proof'),
                      ),
                    if (p.status == 'PendingReview') ...[_review(p, approve: true), _review(p, approve: false)],
                  ],
                ),
              Pager(page: page.page, hasMore: page.hasMore, onPage: (p) => setState(() => _filter = (status: _filter.status, page: p))),
            ],
          ),
        ),
        const SizedBox(height: 16),
        Text('Banking details', style: heading),
        AsyncView(
          value: ref.watch(adminBillingSettingsProvider),
          onRetry: () => reloadAdmin(ref),
          data: (s) => Record(
            s.configured ? '${s.bankName} · ${s.accountName}' : 'EFT is not set up',
            [
              if (s.configured)
                'Account ${s.accountNumber} · branch ${s.branchCode}'
              else
                'Businesses cannot subscribe until all four bank fields are filled in.',
              'Free listed items: ${s.freeItemLimit ?? 'unlimited'}',
            ].join('\n'),
            actions: [FilledButton.tonal(onPressed: () => _editSettings(s), child: const Text('Edit banking details'))],
          ),
        ),
        const SizedBox(height: 16),
        Row(
          children: [
            Expanded(child: Text('Plans', style: heading)),
            TextButton.icon(onPressed: () => _editPlan(null), icon: const Icon(Icons.add), label: const Text('Add plan')),
          ],
        ),
        AsyncView(
          value: ref.watch(adminPlansProvider),
          onRetry: () => reloadAdmin(ref),
          data: (plans) => Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (plans.isEmpty) const EmptyState(icon: Icons.sell_outlined, title: 'No plans yet'),
              for (final plan in plans)
                Card(
                  child: ListTile(
                    title: Text('${plan.name} · ${money(plan.priceZar)} for ${plan.periodDays} days'),
                    subtitle: Text(
                      '${plan.maxCatalogueItems ?? 'Unlimited'} items${plan.featured ? ' · Featured' : ''}${plan.isActive ? '' : ' · Withdrawn'}',
                    ),
                    trailing: const Icon(Icons.edit_outlined),
                    onTap: () => _editPlan(plan),
                  ),
                ),
            ],
          ),
        ),
      ],
    );
  }
}
