import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../../core/network/api_providers.dart';
import '../../core/widgets/common.dart';
import '../../core/widgets/form.dart';
import '../discovery/presentation/business_card.dart';

/// "What do you need?" Suggestions are always real directory listings.
class AssistantPage extends ConsumerStatefulWidget {
  const AssistantPage({super.key});

  @override
  ConsumerState<AssistantPage> createState() => _AssistantPageState();
}

class _AssistantPageState extends ConsumerState<AssistantPage> {
  AssistantAnswer? _answer;

  @override
  Widget build(BuildContext context) {
    final answer = _answer;
    return PageBody(
      title: 'Help me choose',
      maxWidth: 720,
      actions: [TextButton(onPressed: () => context.go('/'), child: const Text('Back to search'))],
      children: [
        const Text(
          'Describe what you need. Your words and public listing details may be processed by an AI service, '
          'so leave out names, phone numbers and addresses.',
        ),
        const SizedBox(height: 12),
        ApiForm(
          submitLabel: 'Suggest businesses',
          fields: const [FieldSpec('question', 'What do you need?', required: true, lines: 3)],
          onSubmit: (v) async {
            final data = await ref.read(apiClientProvider).post('/assistant/recommend', v);
            if (mounted) {
              setState(() => _answer = AssistantAnswer.fromJson(data as Json));
            }
          },
        ),
        if (answer != null) ...[
          const SizedBox(height: 16),
          Semantics(liveRegion: true, child: Text(answer.message)),
          const SizedBox(height: 8),
          for (final business in answer.businesses) BusinessCard(business),
        ],
      ],
    );
  }
}
