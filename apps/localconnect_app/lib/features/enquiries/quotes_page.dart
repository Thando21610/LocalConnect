import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/widgets/common.dart';
import 'providers.dart';
import 'quote_card.dart';

class QuotesPage extends ConsumerWidget {
  const QuotesPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return PageBody(
      title: 'Quotations',
      actions: [
        IconButton(tooltip: 'Refresh', onPressed: () => ref.invalidate(quotesProvider), icon: const Icon(Icons.refresh)),
      ],
      children: [
        AsyncView(
          value: ref.watch(quotesProvider),
          onRetry: () => ref.invalidate(quotesProvider),
          data: (quotes) => quotes.isEmpty
              ? const EmptyState(
                  icon: Icons.request_quote_outlined,
                  title: 'No quotations yet',
                  message: 'Quotations are prepared from a customer enquiry.',
                )
              : Column(children: [for (final q in quotes) QuoteCard(q, showThreadLink: true)]),
        ),
      ],
    );
  }
}
