using System;
using System.Collections.Generic;
using OpenAI;
using UnityEngine;
using UnityEngine.UI;

// 두두 챗봇: 사용자 질문을 GPT API로 보내고 답변을 말풍선으로 표시한다.
// 원본(2024.10.17) 대비 변경점
//  1. API 키를 코드에서 제거하고 환경변수 OPENAI_API_KEY에서 읽는다.
//  2. 시스템 프롬프트가 첫 질문에만 붙던 버그를 고쳐, 매 요청 맨 앞에 항상 넣는다.
//  3. API 호출이 실패해도 입력 버튼이 다시 활성화되도록 예외 처리를 추가했다.
public class NewAIChat : MonoBehaviour
{
    [SerializeField] private InputField inputField;
    [SerializeField] private Button button;
    [SerializeField] private Button recordButton;  // 녹음 시작 버튼
    [SerializeField] private Button stopButton;    // 녹음 중지 버튼
    [SerializeField] private ScrollRect scroll;

    [SerializeField] private RectTransform sent;
    [SerializeField] private RectTransform received;

    [SerializeField] private SysCSV sysCsv; // 대화 기록용 CSV 스크립트 (원본 프로젝트 유실로 미포함)

    private float height;
    private bool isRecording = false;  // 녹음 상태 확인용

    private OpenAIApi openai;

    // 사용자와 두두의 대화 기록 (시스템 프롬프트는 포함하지 않음)
    private readonly List<ChatMessage> messages = new List<ChatMessage>();

    // 음성으로 들었을 때 바로 이해되도록: 쉽고 짧게, 번호 목록 없이, 존댓말로, 2문장 이내
    private const string Prompt =
        "넌 한국의 초등학교 6학년 과학 선생님이야. 예시는 번호를 매기지 말고 조사로 연결해주고 대답은 최대한 쉽고 간결하게 해줘. " +
        "목차도 매기지 말고, 2가지 이상의 방법이 존재할 때 번호 매기지 말고 문장으로 이어서 답해줘. " +
        "존댓말도 대답해주고 문장은 2문장이 넘어가지 않게 대답해줘.";

    private void Start()
    {
        // [변경 1] API 키는 코드에 두지 않고 환경변수에서 읽는다.
        var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (string.IsNullOrEmpty(apiKey))
        {
            Debug.LogError("환경변수 OPENAI_API_KEY가 설정되지 않았습니다.");
            button.interactable = false;
            return;
        }

        openai = new OpenAIApi(apiKey);
        button.onClick.AddListener(SendReply);
    }

    private void Update()
    {
        // Enter 키 하나로 녹음 시작과 중지를 번갈아 한다.
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            if (!isRecording && recordButton != null)
            {
                recordButton.onClick.Invoke();
                isRecording = true;
            }
            else if (isRecording && stopButton != null)
            {
                stopButton.onClick.Invoke();
                isRecording = false;
            }
        }
    }

    // 말풍선을 화면에 추가한다.
    private void AppendMessage(ChatMessage message)
    {
        scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 0);

        var item = Instantiate(message.Role == "user" ? sent : received, scroll.content);
        item.GetChild(0).GetChild(0).GetComponent<Text>().text = message.Content;
        item.anchoredPosition = new Vector2(0, -height);
        LayoutRebuilder.ForceRebuildLayoutImmediate(item);
        height += item.sizeDelta.y;
        scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        scroll.verticalNormalizedPosition = 0;
    }

    private async void SendReply()
    {
        var userInput = inputField.text;
        if (string.IsNullOrWhiteSpace(userInput)) return;

        var newMessage = new ChatMessage { Role = "user", Content = userInput };
        AppendMessage(newMessage);
        messages.Add(newMessage);

        // [변경 2] 시스템 프롬프트를 매 요청 맨 앞에 넣는다.
        // 원본은 첫 질문에만 붙이고 기록에 저장하지 않아, 두 번째 질문부터 규칙이 빠졌다.
        var messageToSend = new List<ChatMessage>
        {
            new ChatMessage { Role = "system", Content = Prompt }
        };
        messageToSend.AddRange(messages);

        // 답을 기다리는 동안 중복 요청을 막는다.
        button.enabled = false;
        inputField.text = "";
        inputField.enabled = false;

        // [변경 3] 호출이 실패해도 입력이 다시 가능하도록 한다.
        try
        {
            var completionResponse = await openai.CreateChatCompletion(new CreateChatCompletionRequest
            {
                Model = "gpt-4",
                Messages = messageToSend
            });

            if (completionResponse.Choices != null && completionResponse.Choices.Count > 0)
            {
                var responseMessage = completionResponse.Choices[0].Message;
                responseMessage.Content = responseMessage.Content.Trim();

                messages.Add(responseMessage);
                AppendMessage(responseMessage);

                // 질문과 답변만 기록한다 (프롬프트 제외).
                if (sysCsv != null) sysCsv.LogToCsv(userInput, responseMessage.Content);
            }
            else
            {
                Debug.LogWarning("GPT 응답이 비어 있습니다.");
            }
        }
        catch (Exception e)
        {
            // 예외 메시지에 요청 정보가 섞일 수 있어 내용 대신 종류만 남긴다.
            Debug.LogError($"GPT 호출 실패: {e.GetType().Name}");
        }
        finally
        {
            button.enabled = true;
            inputField.enabled = true;
        }
    }
}
