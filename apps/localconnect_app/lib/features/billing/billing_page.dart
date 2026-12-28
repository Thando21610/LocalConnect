import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:kite_ui/kite_ui.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../../core/network/api_client.dart';
import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import 'providers.dart';

const _maxProofBytes = 5 * 1024 * 1024;

/// Manual EFT subscription for a business owner. Nothing here says money has arrived:
/// only an administrator's approval does.
class BillingPage extends ConsumerWidget {
  const BillingPage({super.key});

  Future<void> _choose(BuildContext context, WidgetRef ref, Plan plan) => attempt(context, () async {
    await ref.read(apiClientProvider).post('/business/billing/payments', {'planId': plan.id});
    ref.invalidate(billingProvider);
  }, success: 'Payment reference created');

  Future<void> _upload(BuildContext context, WidgetRef ref, Payment payment) => attempt(context, () async {
    final file = await ref.read(proofPickerProvider)();
    if (file == null) return;
    if (file.bytes.length > _maxProofBytes) {
      throw const ApiException('Choose a file of up to 5 MB.');
    }
    await ref.read(apiClientProvider).post('/business/billing/payments/${payment.id}/proof', {
      'fileName': file.name,
      'contentBase64': base64Encode(file.bytes),
    });
    ref.invalidate(billingProvider);
    if (context.mounted) {
      showMessage(context, 'Proof sent. An administrator will check the payment.');
    }
  });

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return PageBody(
      title: 'Subscription',
      actions: [
        TextButton(onPressed: () => context.go('/biz'), child: const Text('Back to dashboard')),
        IconButton(tooltip: 'Refresh', onPressed: () => ref.invalidate(billingProvider), icon: const Icon(Icons.refresh)),
      ],
      children: [
        AsyncView(
          value: ref.watch(billingProvider),
          onRetry: () => ref.invalidate(billingProvider),
          data: (data) => _content(context, ref, data),
        ),
      ],
    );
  }

  Widget _content(BuildContext context, WidgetRef ref, BillingOverview data) {
    final heading = Theme.of(context).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w700);
    final active = data.subscriptions.where((s) => s.active).toList();
    final open = data.payments.where((p) => p.status == 'AwaitingProof' || p.status == 'PendingReview').firstOrNull;
    final settings = data.settings;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        KiteCard(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                active.isEmpty ? 'No paid plan is active' : 'Active: ${active.map((s) => s.planName).toSet().join(', ')}',
                style: heading,
              ),
              for (final s in data.subscriptions.where((s) => s.endsAt.isAfter(DateTime.now())))
                Text('${s.planName}: ${date(s.startsAt)} to ${date(s.endsAt)}'),
              Text('Listed items: ${data.catalogueItems} of ${data.maxCatalogueItems ?? 'unlimited'}'),
              if (data.featured) const Text('Your listing is featured in search.'),
            ],
          ),
        ),
        const SizedBox(height: 16),
        if (!settings.configured)
          const EmptyState(
            icon: Icons.account_balance_outlined,
            title: 'EFT payments are not set up yet',
            message: 'The administrator has not added banking details, so plans cannot be bought.',
          )
        else if (open != null) ...[
          Text(open.status == 'PendingReview' ? 'Waiting for review' : 'Pay by EFT', style: heading),
          KiteCard(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Text('${open.planName} · ${money(open.amountZar)} for ${open.periodDays} days'),
                const SizedBox(height: 8),
                for (final (label, value) in [
                  ('Account name', settings.accountName),
                  ('Bank', settings.bankName),
                  ('Account number', settings.accountNumber),
                  ('Branch code', settings.branchCode),
                  ('Reference', open.reference),
                ])
                  Row(
                    children: [
                      Expanded(child: Text('$label: $value')),
                      IconButton(
                        tooltip: 'Copy $label',
                        icon: const Icon(Icons.copy, size: 16),
                        onPressed: () async {
                          await Clipboard.setData(ClipboardData(text: value!));
                          if (context.mounted) {
                            showMessage(context, '$label copied');
                          }
                        },
                      ),
                    ],
                  ),
                if (settings.instructions != null) Text(settings.instructions!),
                const SizedBox(height: 8),
                if (open.status == 'AwaitingProof')
                  BusyButton(label: 'Upload proof of payment', icon: Icons.upload_file, onPressed: () => _upload(context, ref, open))
                else
                  Text('Proof received (${open.proofFileName}). Your plan starts once an administrator confirms the payment.'),
              ],
            ),
          ),
        ],
        const SizedBox(height: 16),
        Text('Plans', style: heading),
        if (data.plans.isEmpty)
          const EmptyState(icon: Icons.sell_outlined, title: 'No plans are available yet')
        else
          for (final plan in data.plans)
            Card(
              child: ListTile(
                title: Text('${plan.name} · ${money(plan.priceZar)} for ${plan.periodDays} days'),
                subtitle: Text(
                  [
                    ?plan.description,
                    plan.maxCatalogueItems == null ? 'Unlimited listed items' : 'Up to ${plan.maxCatalogueItems} listed items',
                    if (plan.featured) 'Featured in search',
                  ].join('\n'),
                ),
                trailing: settings.configured && open?.status != 'PendingReview'
                    ? FilledButton.tonal(onPressed: () => _choose(context, ref, plan), child: Text('Choose ${plan.name}'))
                    : null,
              ),
            ),
        if (data.payments.isNotEmpty) ...[
          const SizedBox(height: 16),
          Text('Payment history', style: heading),
          for (final p in data.payments)
            Card(
              child: ListTile(
                title: Text('${p.reference} · ${money(p.amountZar)}'),
                subtitle: Text(['${p.planName} · ${date(p.createdAt)}', ?p.reviewNote].join('\n')),
                trailing: StatusBadge(p.status),
              ),
            ),
        ],
      ],
    );
  }
}
