import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import '../../core/widgets/form.dart';
import '../auth/session.dart';
import 'providers.dart';
import 'quote_card.dart';

class ThreadPage extends ConsumerWidget {
  const ThreadPage({super.key, required this.id});

  final String id;

  void _reload(WidgetRef ref) {
    ref.invalidate(threadProvider(id));
    ref.invalidate(inboxProvider);
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final user = ref.watch(sessionProvider).user;
    final isBusiness = user?.role == Role.businessOwner;
    return PageBody(
      children: [
        Wrap(
          alignment: WrapAlignment.spaceBetween,
          children: [
            TextButton.icon(
              onPressed: () => context.go(isBusiness ? '/biz/enquiries' : '/enquiries'),
              icon: const Icon(Icons.arrow_back),
              label: const Text('All enquiries'),
            ),
            IconButton(tooltip: 'Refresh', onPressed: () => _reload(ref), icon: const Icon(Icons.refresh)),
          ],
        ),
        AsyncView(
          value: ref.watch(threadProvider(id)),
          onRetry: () => _reload(ref),
          data: (thread) {
            final e = thread.enquiry;
            final closed = e.status == 'Closed';
            return Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Row(
                  children: [
                    Expanded(child: Text(e.subject, style: Theme.of(context).textTheme.titleLarge)),
                    StatusBadge(e.status),
                  ],
                ),
                Text([
                  if (isBusiness) e.customerName else e.businessName,
                  if (thread.itemName != null) 'About: ${thread.itemName}',
                ].join(' · ')),
                const SizedBox(height: 12),
                for (final m in thread.messages)
                  Align(
                    alignment: m.senderId == user?.id ? Alignment.centerRight : Alignment.centerLeft,
                    child: ConstrainedBox(
                      constraints: const BoxConstraints(maxWidth: 520),
                      child: Card(
                        color: m.senderId == user?.id ? Theme.of(context).colorScheme.primaryContainer : null,
                        child: Padding(
                          padding: const EdgeInsets.all(12),
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text('${m.senderName} · ${dateTime(m.createdAt)}', style: Theme.of(context).textTheme.labelSmall),
                              const SizedBox(height: 4),
                              Text(m.body),
                            ],
                          ),
                        ),
                      ),
                    ),
                  ),
                for (final q in thread.quotes) QuoteCard(q),
                const SizedBox(height: 12),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    if (!closed)
                      FilledButton.icon(
                        onPressed: () => showFormDialog(
                          context,
                          title: 'Reply',
                          submitLabel: 'Send reply',
                          fields: const [FieldSpec('body', 'Message', required: true, lines: 4)],
                          onSubmit: (v) async {
                            await ref.read(apiClientProvider).post('/enquiries/$id/messages', v);
                            _reload(ref);
                          },
                        ),
                        icon: const Icon(Icons.reply, size: 18),
                        label: const Text('Reply'),
                      ),
                    if (isBusiness && !closed)
                      FilledButton.tonalIcon(
                        onPressed: () => context.go('/biz/quote?enquiry=$id'),
                        icon: const Icon(Icons.request_quote_outlined, size: 18),
                        label: const Text('Create quotation'),
                      ),
                    if (!closed)
                      BusyButton(
                        tonal: true,
                        label: 'Close enquiry',
                        onPressed: () => attempt(context, () async {
                          await ref.read(apiClientProvider).put('/enquiries/$id/status', {'status': 'Closed'});
                          _reload(ref);
                        }, success: 'Enquiry closed'),
                      )
                    else if (isBusiness)
                      BusyButton(
                        tonal: true,
                        label: 'Reopen enquiry',
                        onPressed: () => attempt(context, () async {
                          await ref.read(apiClientProvider).put('/enquiries/$id/status', {'status': 'InProgress'});
                          _reload(ref);
                        }),
                      ),
                  ],
                ),
              ],
            );
          },
        ),
      ],
    );
  }
}
