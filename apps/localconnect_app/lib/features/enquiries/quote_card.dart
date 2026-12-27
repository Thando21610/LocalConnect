import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:kite_ui/kite_ui.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import '../../core/widgets/form.dart';
import '../auth/session.dart';
import 'providers.dart';

/// A quotation with the actions available to the signed-in side.
class QuoteCard extends ConsumerWidget {
  const QuoteCard(this.quote, {super.key, this.showThreadLink = false});

  final Quote quote;
  final bool showThreadLink;

  void _reload(WidgetRef ref) {
    ref.invalidate(quotesProvider);
    ref.invalidate(inboxProvider);
    ref.invalidate(threadProvider(quote.enquiryId));
  }

  Future<void> _respond(BuildContext context, WidgetRef ref, bool accept) => showFormDialog(
        context,
        title: accept ? 'Accept quotation' : 'Decline quotation',
        submitLabel: accept ? 'Confirm accept' : 'Confirm decline',
        success: accept ? 'Quotation accepted' : 'Quotation declined',
        fields: const [FieldSpec('comment', 'Comment (optional)', lines: 2)],
        onSubmit: (v) async {
          await ref.read(apiClientProvider).post('/quotes/${quote.id}/respond', {'accept': accept, 'comment': v['comment']});
          _reload(ref);
        },
      );

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final role = ref.watch(sessionProvider).user?.role;
    final isBusiness = role == Role.businessOwner;
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 6),
      child: KiteCard(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Row(
              children: [
                Expanded(child: Text('Quotation: ${quote.subject}', style: const TextStyle(fontWeight: FontWeight.w700))),
                StatusBadge(quote.status),
              ],
            ),
            Text('${isBusiness ? quote.customerName : quote.businessName} · valid until ${date(quote.validUntil)}'),
            const Divider(),
            for (final line in quote.lines)
              Padding(
                padding: const EdgeInsets.symmetric(vertical: 2),
                child: Row(
                  children: [
                    Expanded(child: Text('${line.description}  (${line.quantity % 1 == 0 ? line.quantity.toInt() : line.quantity} × ${money(line.unitPrice)})')),
                    Text(money(line.lineTotal)),
                  ],
                ),
              ),
            const Divider(),
            Row(
              children: [
                const Expanded(child: Text('Total', style: TextStyle(fontWeight: FontWeight.w800))),
                Text(money(quote.total), style: const TextStyle(fontWeight: FontWeight.w800)),
              ],
            ),
            if (quote.notes != null) ...[const SizedBox(height: 8), Text(quote.notes!)],
            if (quote.responseComment != null) Text('Customer comment: ${quote.responseComment}'),
            const SizedBox(height: 8),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                if (role == Role.customer && quote.status == 'Sent') ...[
                  FilledButton(onPressed: () => _respond(context, ref, true), child: const Text('Accept')),
                  OutlinedButton(onPressed: () => _respond(context, ref, false), child: const Text('Decline')),
                ],
                if (isBusiness && quote.status == 'Draft') ...[
                  BusyButton(
                    label: 'Send to customer',
                    onPressed: () => attempt(context, () async {
                      await ref.read(apiClientProvider).post('/business/quotes/${quote.id}/send');
                      _reload(ref);
                    }, success: 'Quotation sent'),
                  ),
                  OutlinedButton(
                    onPressed: () => context.go('/biz/quote?enquiry=${quote.enquiryId}&quote=${quote.id}'),
                    child: const Text('Edit draft'),
                  ),
                ],
                if (showThreadLink)
                  TextButton(onPressed: () => context.go('/enquiries/${quote.enquiryId}'), child: const Text('Open conversation')),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
